using System.Runtime.InteropServices.WindowsRuntime;
using NothingX.Core.Protocol;
using NothingX.Core.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace NothingX.Bluetooth.Windows;

/// <summary>
/// Native Windows 10/11 Bluetooth Classic SPP (RFCOMM) transport using WinRT
/// RfcommDeviceService + StreamSocket.
///
/// Uses WinRT instead of legacy Winsock AF_BTH because newer CMF/Nothing firmware
/// (e.g. CMF Buds 2 Plus B184) rejects AF_BTH with WSAEADDRNOTAVAIL while WinRT
/// StreamSocket succeeds reliably (verified by ear-tray and Nothing-Ear-PC).
/// </summary>
public sealed class WinRtRfcommTransport : INothingTransport
{
    private const int HResultAddrInUse = unchecked((int)0x80072740); // WSAEADDRINUSE (10048)

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private BluetoothDevice? _device;
    private RfcommDeviceService? _service;
    private StreamSocket? _socket;
    private DataReader? _reader;
    private DataWriter? _writer;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;

    public bool IsConnected => _socket is not null;
    public bool IsSimulated => false;
    public string? ConnectedDeviceId { get; private set; }
    public string? ConnectedDeviceName { get; private set; }
    public string? ConnectedMacAddress { get; private set; }

    public event Action<byte[]>? BytesReceived;
    public event Action<string>? Disconnected;
    public event Action<string, string>? DiagnosticLog;

    public async Task<IReadOnlyList<PairedDeviceInfo>> DiscoverDevicesAsync(CancellationToken ct = default)
    {
        var results = new List<PairedDeviceInfo>();
        string selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var devices = await DeviceInformation.FindAllAsync(selector);

        foreach (var info in devices)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var btDevice = await BluetoothDevice.FromIdAsync(info.Id);
                if (btDevice is null) continue;

                string mac = FormatMac(btDevice.BluetoothAddress);
                bool connected = btDevice.ConnectionStatus == BluetoothConnectionStatus.Connected;
                bool hasNothingSpp = false;

                // Cached-only lookup during discovery to avoid disturbing active RFCOMM channels.
                try
                {
                    var spp = await btDevice.GetRfcommServicesForIdAsync(
                        RfcommServiceId.FromUuid(NothingCommands.SppServiceUuid),
                        BluetoothCacheMode.Cached);
                    hasNothingSpp = spp.Services.Count > 0;
                    foreach (var s in spp.Services) s.Dispose();

                    if (!hasNothingSpp)
                    {
                        var fp = await btDevice.GetRfcommServicesForIdAsync(
                            RfcommServiceId.FromUuid(NothingCommands.FastPairServiceUuid),
                            BluetoothCacheMode.Cached);
                        hasNothingSpp = fp.Services.Count > 0;
                        foreach (var s in fp.Services) s.Dispose();
                    }
                }
                catch
                {
                    // Fall back to name hint if RFCOMM cache isn't populated yet.
                }

                results.Add(new PairedDeviceInfo(
                    info.Id,
                    string.IsNullOrWhiteSpace(info.Name) ? mac : info.Name,
                    mac,
                    connected,
                    hasNothingSpp,
                    IsSimulated: false));
            }
            catch (Exception ex)
            {
                DiagnosticLog?.Invoke("AUTH", $"Skipping device {info.Name}: {CleanMessage(ex.Message)}");
            }
        }

        return results
            .OrderByDescending(d => d.SupportsNothingSpp)
            .ThenByDescending(d => IsLikelyNothingName(d.Name))
            .ThenByDescending(d => d.IsConnected)
            .ThenBy(d => d.Name)
            .ToList();
    }

    public static bool IsLikelyNothingName(string name)
        => name.Contains("Nothing", StringComparison.OrdinalIgnoreCase)
            || name.Contains("CMF", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Ear (", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Buds", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Headphone", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Neckband", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Clip", StringComparison.OrdinalIgnoreCase);

    private const int ConnectTimeoutMs = 10000;

    public async Task ConnectAsync(PairedDeviceInfo device, CancellationToken ct = default)
    {
        await _lifecycleLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await DisconnectInternalAsync(raiseEvent: false, "Reconnecting").ConfigureAwait(false);
            DiagnosticLog?.Invoke("AUTH", $"Resolving paired device {device.Name} ({device.MacAddress})");

            // Attempt 1: direct RfcommDeviceService selector (or cached SDP).
            // On WSAEADDRINUSE (0x80072740), fully release handles, wait 1.8s for Windows
            // bthport teardown / phone handoff, then retry once with uncached SDP + service.ProtectionLevel.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                bool forceUncached = attempt > 0;
                try
                {
                    await ConnectOnceAsync(device, forceUncached, ct).ConfigureAwait(false);
                    return;
                }
                catch (Exception ex) when (IsAddressInUse(ex))
                {
                    await DisconnectInternalAsync(raiseEvent: false, "SPP channel busy").ConfigureAwait(false);
                    if (attempt == 0)
                    {
                        DiagnosticLog?.Invoke("WARN", "RFCOMM channel busy (0x80072740 / WSAEADDRINUSE); releasing handle, waiting 1.8s, and retrying with uncached SDP...");
                        await Task.Delay(1800, ct).ConfigureAwait(false);
                        continue;
                    }

                    throw new InvalidOperationException(
                        "SPP channel is busy (Dual Connection / another app). Close Nothing X on your phone or toggle phone BT off briefly, then click Connect.",
                        ex);
                }
                catch
                {
                    await DisconnectInternalAsync(raiseEvent: false, "Connect failed").ConfigureAwait(false);
                    throw;
                }
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private async Task ConnectOnceAsync(PairedDeviceInfo device, bool forceUncached, CancellationToken ct)
    {
        string resolvePath = "BluetoothDevice";
        RfcommDeviceService? directService = null;

        if (!forceUncached && !string.IsNullOrWhiteSpace(device.MacAddress))
        {
            directService = await TryResolveViaServiceSelectorAsync(device.MacAddress, NothingCommands.SppServiceUuid, ct).ConfigureAwait(false);
            if (directService is not null)
            {
                resolvePath = "RfcommSelector";
                _service = directService;
                _device = directService.Device;
            }
        }

        if (_service is null)
        {
            _device = await BluetoothDevice.FromIdAsync(device.Id)
                ?? throw new InvalidOperationException($"Could not open Windows Bluetooth device '{device.Name}'. Ensure it is paired in Windows Settings.");

            DiagnosticLog?.Invoke("AUTH", $"Windows BT status for '{_device.Name}': {_device.ConnectionStatus}");

            RfcommDeviceServicesResult rfcommResult;
            if (!forceUncached)
            {
                rfcommResult = await _device.GetRfcommServicesForIdAsync(
                    RfcommServiceId.FromUuid(NothingCommands.SppServiceUuid),
                    BluetoothCacheMode.Cached);
            }
            else
            {
                DiagnosticLog?.Invoke("AUTH", "Querying fresh uncached SDP for Nothing SPP...");
                rfcommResult = await _device.GetRfcommServicesForIdAsync(
                    RfcommServiceId.FromUuid(NothingCommands.SppServiceUuid),
                    BluetoothCacheMode.Uncached);
            }

            if (rfcommResult.Services.Count == 0 && !forceUncached)
            {
                DiagnosticLog?.Invoke("AUTH", $"No cached Nothing SPP service (status={rfcommResult.Error}); running uncached SDP query...");
                rfcommResult = await _device.GetRfcommServicesForIdAsync(
                    RfcommServiceId.FromUuid(NothingCommands.SppServiceUuid),
                    BluetoothCacheMode.Uncached);
            }

            if (rfcommResult.Services.Count == 0 && _device.ConnectionStatus == BluetoothConnectionStatus.Connected)
            {
                await Task.Delay(800, ct).ConfigureAwait(false);
                rfcommResult = await _device.GetRfcommServicesForIdAsync(
                    RfcommServiceId.FromUuid(NothingCommands.SppServiceUuid),
                    BluetoothCacheMode.Uncached);
            }

            if (rfcommResult.Services.Count == 0)
            {
                DiagnosticLog?.Invoke("AUTH", $"Uncached SPP empty (status={rfcommResult.Error}); trying Fast Pair UUID...");
                rfcommResult = await _device.GetRfcommServicesForIdAsync(
                    RfcommServiceId.FromUuid(NothingCommands.FastPairServiceUuid),
                    BluetoothCacheMode.Uncached);
            }

            if (rfcommResult.Services.Count == 0)
            {
                try
                {
                    var all = await _device.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
                    if (all.Services.Count > 0)
                    {
                        string list = string.Join(", ", all.Services.Select(s => s.ServiceId.Uuid.ToString()));
                        DiagnosticLog?.Invoke("WARN", $"Found {all.Services.Count} other RFCOMM UUID(s) on '{device.Name}': {list}");
                        foreach (var s in all.Services) s.Dispose();
                    }
                    else
                    {
                        DiagnosticLog?.Invoke("WARN", $"No RFCOMM services reported by '{device.Name}' (status={all.Error}).");
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticLog?.Invoke("WARN", $"Failed to enumerate RFCOMM services: {CleanMessage(ex.Message)}");
                }

                throw new InvalidOperationException(
                    $"Nothing SPP service ({NothingCommands.SppServiceUuid}) was not found on '{device.Name}' (Bluetooth error: {rfcommResult.Error}). " +
                    "Make sure the earbuds are out of the charging case, connected to Windows audio, and Bluetooth is enabled.");
            }

            _service = rfcommResult.Services[0];
            for (int i = 1; i < rfcommResult.Services.Count; i++)
            {
                rfcommResult.Services[i].Dispose();
            }
        }

        SocketProtectionLevel primaryProtection = forceUncached
            ? _service.ProtectionLevel
            : SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication;

        DiagnosticLog?.Invoke("OPEN", $"Connecting StreamSocket ({resolvePath}) to ch={_service.ConnectionServiceName}, protection={primaryProtection}...");
        _socket = await ConnectSocketWithFallbackAsync(_service, primaryProtection, ct).ConfigureAwait(false);

        _reader = new DataReader(_socket.InputStream)
        {
            InputStreamOptions = InputStreamOptions.Partial
        };
        _writer = new DataWriter(_socket.OutputStream);

        ConnectedDeviceId = device.Id;
        ConnectedDeviceName = _device?.Name ?? device.Name;
        ConnectedMacAddress = _device is not null ? FormatMac(_device.BluetoothAddress) : device.MacAddress;

        if (_device is not null)
        {
            _device.ConnectionStatusChanged += OnDeviceConnectionStatusChanged;
        }
        _readCts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token), _readCts.Token);

        DiagnosticLog?.Invoke("OPEN", $"RFCOMM session established with {ConnectedDeviceName} [{ConnectedMacAddress}]");
    }

    private async Task<RfcommDeviceService?> TryResolveViaServiceSelectorAsync(string targetMac, Guid serviceUuid, CancellationToken ct)
    {
        try
        {
            string normTarget = targetMac.Replace(":", "").Replace("-", "").Trim();
            string selector = RfcommDeviceService.GetDeviceSelector(RfcommServiceId.FromUuid(serviceUuid));
            var matches = await DeviceInformation.FindAllAsync(selector);
            foreach (var info in matches)
            {
                ct.ThrowIfCancellationRequested();
                RfcommDeviceService? svc = null;
                try
                {
                    svc = await RfcommDeviceService.FromIdAsync(info.Id);
                    if (svc?.Device is null)
                    {
                        svc?.Dispose();
                        continue;
                    }
                    string mac = FormatMac(svc.Device.BluetoothAddress).Replace(":", "");
                    if (string.Equals(mac, normTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        return svc;
                    }
                    svc.Dispose();
                }
                catch
                {
                    svc?.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog?.Invoke("AUTH", $"Direct RFCOMM selector skipped: {CleanMessage(ex.Message)}");
        }
        return null;
    }

    private async Task<StreamSocket> ConnectSocketWithFallbackAsync(
        RfcommDeviceService service,
        SocketProtectionLevel primaryProtection,
        CancellationToken ct)
    {
        var levels = new List<SocketProtectionLevel> { primaryProtection };
        if (service.ProtectionLevel != primaryProtection)
        {
            levels.Add(service.ProtectionLevel);
        }
        if (!levels.Contains(SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication))
        {
            levels.Add(SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);
        }
        if (!levels.Contains(SocketProtectionLevel.PlainSocket))
        {
            levels.Add(SocketProtectionLevel.PlainSocket);
        }

        Exception? lastErr = null;
        for (int i = 0; i < levels.Count; i++)
        {
            var level = levels[i];
            var socket = new StreamSocket();
            try
            {
                await ConnectWithTimeoutAsync(
                    socket,
                    service.ConnectionHostName,
                    service.ConnectionServiceName,
                    level,
                    ct).ConfigureAwait(false);
                return socket;
            }
            catch (Exception ex) when (IsAddressInUse(ex))
            {
                try { socket.Dispose(); } catch { }
                throw; // Never hammer alternate protection levels immediately on WSAEADDRINUSE.
            }
            catch (Exception ex)
            {
                lastErr = ex;
                try { socket.Dispose(); } catch { }
                if (i < levels.Count - 1)
                {
                    DiagnosticLog?.Invoke("WARN", $"RFCOMM connect failed with {level} ({CleanMessage(ex.Message)}); trying {levels[i + 1]}...");
                    await Task.Delay(250, ct).ConfigureAwait(false);
                }
            }
        }

        throw lastErr ?? new InvalidOperationException("Failed to open Bluetooth RFCOMM socket.");
    }

    private static async Task ConnectWithTimeoutAsync(
        StreamSocket socket,
        global::Windows.Networking.HostName hostName,
        string serviceName,
        SocketProtectionLevel protectionLevel,
        CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(ConnectTimeoutMs);

        Task connectTask = socket.ConnectAsync(hostName, serviceName, protectionLevel).AsTask();
        var cancelTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = timeoutCts.Token.Register(() => cancelTcs.TrySetResult());

        Task finished = await Task.WhenAny(connectTask, cancelTcs.Task).ConfigureAwait(false);
        if (finished != connectTask)
        {
            _ = connectTask.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            try { socket.Dispose(); } catch { }
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"Timed out after {ConnectTimeoutMs / 1000}s opening Bluetooth RFCOMM channel.");
        }

        await connectTask.ConfigureAwait(false);
    }

    public static bool IsAddressInUse(Exception ex)
    {
        for (Exception? cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur.HResult == HResultAddrInUse) return true;
        }
        return ex.Message.Contains("Only one usage of each socket address", StringComparison.OrdinalIgnoreCase);
    }

    private static string CleanMessage(string message)
    {
        var lines = message
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return string.Join(" ", lines);
    }

    public async Task SendAsync(byte[] frame, CancellationToken ct = default)
    {
        if (_writer is null)
        {
            throw new InvalidOperationException("RFCOMM socket is not connected.");
        }

        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _writer.WriteBytes(frame);
            await _writer.StoreAsync();
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _reader is not null)
            {
                uint loaded = await _reader.LoadAsync(512).AsTask(ct).ConfigureAwait(false);
                if (loaded == 0)
                {
                    DiagnosticLog?.Invoke("CLOSE", "Remote earbud closed RFCOMM stream.");
                    break;
                }

                byte[] chunk = new byte[loaded];
                _reader.ReadBytes(chunk);
                BytesReceived?.Invoke(chunk);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal disconnect.
        }
        catch (Exception ex)
        {
            DiagnosticLog?.Invoke("CLOSE", $"RFCOMM read terminated: {ex.Message}");
        }
        finally
        {
            await DisconnectInternalAsync(raiseEvent: true, "Connection lost").ConfigureAwait(false);
        }
    }

    private void OnDeviceConnectionStatusChanged(BluetoothDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
        {
            _ = DisconnectInternalAsync(raiseEvent: true, "Bluetooth link disconnected");
        }
    }

    public Task DisconnectAsync()
        => DisconnectInternalAsync(raiseEvent: false, "Disconnected");

    private Task DisconnectInternalAsync(bool raiseEvent, string reason)
    {
        bool wasConnected = _socket is not null || _device is not null;
        try { _readCts?.Cancel(); } catch { }
        try { _reader?.DetachStream(); _reader?.Dispose(); } catch { }
        try { _writer?.DetachStream(); _writer?.Dispose(); } catch { }
        try { _socket?.Dispose(); } catch { }
        try { _service?.Dispose(); } catch { }
        if (_device is not null)
        {
            try { _device.ConnectionStatusChanged -= OnDeviceConnectionStatusChanged; } catch { }
            try { _device.Dispose(); } catch { }
        }

        _readCts?.Dispose();
        _readCts = null;
        _reader = null;
        _writer = null;
        _socket = null;
        _service = null;
        _device = null;
        ConnectedDeviceId = null;
        ConnectedDeviceName = null;
        ConnectedMacAddress = null;

        if (raiseEvent && wasConnected)
        {
            Disconnected?.Invoke(reason);
        }
        return Task.CompletedTask;
    }

    public static string FormatMac(ulong bluetoothAddress)
    {
        byte[] bytes = BitConverter.GetBytes(bluetoothAddress);
        return $"{bytes[5]:X2}:{bytes[4]:X2}:{bytes[3]:X2}:{bytes[2]:X2}:{bytes[1]:X2}:{bytes[0]:X2}";
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync().ConfigureAwait(false);
        _writeLock.Dispose();
        _lifecycleLock.Dispose();
    }
}
