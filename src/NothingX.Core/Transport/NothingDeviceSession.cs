using NothingX.Core.Devices;
using NothingX.Core.Protocol;
using NothingX.Core.Settings;

namespace NothingX.Core.Transport;

/// <summary>
/// High-level Nothing / CMF device session manager:
/// - Streams incoming RFCOMM bytes through FrameCodec
/// - Runs ordered handshake (0xC01C ModelId -> 0xC006 Serial -> 0xC042 FW -> 0xF00A UTC sync -> full read probe)
/// - Serializes all 0xF0xx writes through SetCommandQueue with 2s ACK timeout
/// - Polls battery periodically and processes unsolicited 0xE0xx pushes
/// - Retains a ring buffer of packet diagnostics (AUTH / OPEN / TX / RX / PUSH / ACK / WARN / CLOSE)
/// </summary>
public sealed class NothingDeviceSession : IAsyncDisposable
{
    private const int MaxPacketLogs = 300;
    private const int MaxDualListPages = 20;
    private readonly FrameCodec _codec = new();
    private readonly SetCommandQueue _setQueue;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly object _logLock = new();
    private readonly LinkedList<PacketLogEntry> _logs = new();
    private readonly object _dualLock = new();
    private readonly List<DualConnectedDevice> _dualStaging = new();
    private int _dualListRequests;
    private readonly AppSettings _settings;

    private INothingTransport? _transport;
    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;

    private bool _isConnecting;
    public bool IsConnecting => Volatile.Read(ref _isConnecting);
    public DeviceStateSnapshot State { get; } = new();

    public event Action<DeviceStateSnapshot>? StateChanged;
    public event Action<PacketLogEntry>? LogAdded;

    public NothingDeviceSession(AppSettings settings)
    {
        _settings = settings;
        _setQueue = new SetCommandQueue(SendWriteFrameRawAsync, _codec.NextSequence, TimeSpan.FromSeconds(2));
        _setQueue.TimedOut += (cmd, seq, msg) =>
            AddLog("WARN", $"Timeout waiting for ACK of 0x{cmd:X4} (seq={seq}): {msg}", "");
    }

    public IReadOnlyList<PacketLogEntry> GetLogs()
    {
        lock (_logLock)
        {
            return _logs.ToList();
        }
    }

    public void ClearLogs()
    {
        lock (_logLock)
        {
            _logs.Clear();
        }
    }

    public void AddDiagnosticLog(string direction, string summary, string hex = "")
        => AddLog(direction, summary, hex);

    public void SetConnectionStatus(string status)
    {
        if (State.IsConnected || string.Equals(State.ConnectionStatus, status, StringComparison.Ordinal))
        {
            return;
        }
        State.ConnectionStatus = status;
        NotifyStateChanged();
    }

    public void AttachTransport(INothingTransport transport)
    {
        var old = DetachAndSwapTransport(transport);
        if (old is not null && !ReferenceEquals(old, transport))
        {
            _ = old.DisposeAsync();
        }
    }

    public async Task AttachTransportAsync(INothingTransport transport)
    {
        var old = DetachAndSwapTransport(transport);
        if (old is not null && !ReferenceEquals(old, transport))
        {
            await old.DisposeAsync().ConfigureAwait(false);
        }
    }

    private INothingTransport? DetachAndSwapTransport(INothingTransport transport)
    {
        var old = _transport;
        if (old is not null)
        {
            old.BytesReceived -= OnBytesReceived;
            old.Disconnected -= OnTransportDisconnected;
            old.DiagnosticLog -= OnTransportDiagnostic;
        }
        _transport = transport;
        _transport.BytesReceived += OnBytesReceived;
        _transport.Disconnected += OnTransportDisconnected;
        _transport.DiagnosticLog += OnTransportDiagnostic;
        return old;
    }

    public async Task<IReadOnlyList<PairedDeviceInfo>> DiscoverAsync(CancellationToken ct = default)
    {
        if (_transport is null)
        {
            return [];
        }
        return await _transport.DiscoverDevicesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Atomically swaps in a new transport and connects under _connectLock so overlapping
    /// auto-connect and manual Connect clicks can never dispose an in-flight RFCOMM socket.
    /// </summary>
    public async Task ConnectWithTransportAsync(INothingTransport transport, PairedDeviceInfo device, CancellationToken ct = default)
    {
        if (!await _connectLock.WaitAsync(TimeSpan.FromSeconds(12), ct).ConfigureAwait(false))
        {
            await transport.DisposeAsync().ConfigureAwait(false);
            throw new InvalidOperationException("A connection attempt is already in progress. Please wait a moment and try again.");
        }

        Volatile.Write(ref _isConnecting, true);
        try
        {
            await AttachTransportAsync(transport).ConfigureAwait(false);
            await ConnectCoreAsync(device, ct).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _isConnecting, false);
            _connectLock.Release();
        }
    }

    public async Task ConnectAsync(PairedDeviceInfo device, CancellationToken ct = default)
    {
        if (_transport is null)
        {
            throw new InvalidOperationException("No transport attached.");
        }

        if (!await _connectLock.WaitAsync(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException("A connection attempt is already in progress.");
        }

        Volatile.Write(ref _isConnecting, true);
        try
        {
            await ConnectCoreAsync(device, ct).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _isConnecting, false);
            _connectLock.Release();
        }
    }

    private async Task ConnectCoreAsync(PairedDeviceInfo device, CancellationToken ct)
    {
        if (_transport is null)
        {
            throw new InvalidOperationException("No transport attached.");
        }

        StopPolling();
        _codec.Reset();
        _setQueue.CancelPending();

        State.ConnectionStatus = "Connecting…";
        State.DeviceName = device.Name;
        State.MacAddress = device.MacAddress;
        NotifyStateChanged();

        AddLog("OPEN", $"Opening SPP ({NothingCommands.SppServiceUuid}) to {device.Name} [{device.MacAddress}]", "");
        try
        {
            await _transport.ConnectAsync(device, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            MarkDisconnected(FormatShortStatusError(ex));
            throw;
        }

        State.IsConnected = true;
        State.IsSimulated = _transport.IsSimulated;
        State.ConnectionStatus = _transport.IsSimulated ? "Connected (Simulator)" : "Connected";
        State.DeviceName = _transport.ConnectedDeviceName ?? device.Name;
        State.MacAddress = _transport.ConnectedMacAddress ?? device.MacAddress;
        State.Profile = DeviceCatalog.Resolve(null, null, State.DeviceName);
        State.ProfileId = State.Profile.Id;
        State.Battery = BatteryState.Empty;
        ResetDualState();
        NotifyStateChanged();

        await RunInitialHandshakeAsync(ct).ConfigureAwait(false);
        StartPolling();
    }

    public static string FormatShortStatusError(Exception ex)
    {
        string full = FormatError(ex);
        if (full.Contains("SPP channel is busy", StringComparison.OrdinalIgnoreCase) ||
            full.Contains("Only one usage of each socket address", StringComparison.OrdinalIgnoreCase))
        {
            return "SPP channel busy · close phone app or retrying";
        }
        return full.Length > 78 ? $"Connect failed: {full[..75]}…" : $"Connect failed: {full}";
    }

    public static string FormatError(Exception ex)
    {
        var lines = ex.Message
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        string msg = string.Join(" ", lines);
        return msg.Length > 260 ? msg[..260] + "…" : msg;
    }

    public async Task DisconnectAsync()
    {
        StopPolling();
        _setQueue.CancelPending();
        if (_transport is not null && _transport.IsConnected)
        {
            await _transport.DisconnectAsync().ConfigureAwait(false);
        }
        MarkDisconnected("Disconnected");
    }

    public async Task RefreshAllAsync(CancellationToken ct = default)
    {
        if (_transport is null || !_transport.IsConnected)
        {
            return;
        }

        ushort[] reads =
        [
            NothingCommands.ReadBattery,
            NothingCommands.ReadAnc,
            State.Profile?.EqSystem == EqSystemType.ListeningMode
                ? NothingCommands.ReadListeningMode
                : NothingCommands.ReadEqPreset,
            NothingCommands.ReadLatency,
            NothingCommands.ReadInEar,
            NothingCommands.ReadEnhancedBass,
            NothingCommands.ReadSpatialAudio,
            NothingCommands.ReadDualEnable,
            NothingCommands.ReadDualList,
            NothingCommands.ReadPersonalizedAnc,
            NothingCommands.ReadMimiEnable,
            NothingCommands.ReadSoundProfileId,
            NothingCommands.ReadCustomEq,
            NothingCommands.ReadAdvancedEqStatus,
            NothingCommands.ReadAdvancedEqBands,
            NothingCommands.ReadGestures,
            NothingCommands.ReadLedCaseColor,
            NothingCommands.ReadSuperMicEnable,
            NothingCommands.ReadCallTransparency,
            NothingCommands.ReadWalkieTalkieMode,
            NothingCommands.ReadLongPowerMode,
            NothingCommands.ReadFindState
        ];

        foreach (ushort cmd in reads)
        {
            if (cmd == NothingCommands.ReadDualList)
            {
                await RequestDualListAsync(ct).ConfigureAwait(false);
            }
            else
            {
                await SendReadAsync(cmd, ct).ConfigureAwait(false);
            }
            await Task.Delay(60, ct).ConfigureAwait(false);
        }
    }

    public Task<bool> SetAncAsync(AncMode mode, AncStrength strength, CancellationToken ct = default)
    {
        State.AncMode = mode;
        State.AncStrength = strength;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetAnc, PayloadCodec.EncodeAnc(mode, strength), ct);
    }

    public Task<bool> SetEqPresetAsync(int presetIndex, CancellationToken ct = default)
    {
        State.EqPresetIndex = presetIndex;
        NotifyStateChanged();
        ushort cmd = State.Profile?.EqSystem == EqSystemType.ListeningMode
            ? NothingCommands.SetListeningMode
            : NothingCommands.SetEqPreset;
        return SendWriteAsync(cmd, PayloadCodec.EncodeEqPreset(presetIndex), ct);
    }

    public Task<bool> SetCustomEqAsync(float bass, float mid, float treble, CancellationToken ct = default)
    {
        State.CustomBass = Math.Clamp(bass, -6f, 6f);
        State.CustomMid = Math.Clamp(mid, -6f, 6f);
        State.CustomTreble = Math.Clamp(treble, -6f, 6f);
        NotifyStateChanged();
        var spec = State.Profile?.CustomEqSpec ?? CustomEqSpec.DefaultTws;
        return SendWriteAsync(NothingCommands.SetCustomEq, PayloadCodec.EncodeCustomEq(State.CustomBass, State.CustomMid, State.CustomTreble, spec), ct);
    }

    public Task<bool> SetAdvancedEqEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        State.AdvancedEqEnabled = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetAdvancedEqEnabled, [enabled ? (byte)1 : (byte)0, 0x00], ct);
    }

    public Task<bool> SetAdvancedEqBandsAsync(IReadOnlyList<EqBand> bands, CancellationToken ct = default)
    {
        State.AdvancedEqBands = [.. bands];
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetAdvancedEqBands, PayloadCodec.EncodeAdvancedEqBands(bands), ct);
    }

    public Task<bool> SetEnhancedBassAsync(bool enabled, int level, CancellationToken ct = default)
    {
        bool threeStage = State.Profile?.Features.ThreeStageBass == true;
        State.BassEnhanceEnabled = enabled;
        State.BassEnhanceLevel = Math.Clamp(level, 1, threeStage ? 3 : 5);
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetEnhancedBass, PayloadCodec.EncodeEnhancedBass(enabled, State.BassEnhanceLevel, threeStage), ct);
    }

    public Task<bool> SetSpatialAudioAsync(SpatialAudioMode mode, CancellationToken ct = default)
    {
        State.SpatialAudioMode = mode;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetSpatialAudio, PayloadCodec.EncodeSpatialAudio(mode), ct);
    }

    public Task<bool> SetInEarDetectionAsync(bool enabled, CancellationToken ct = default)
    {
        State.InEarDetection = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetInEar, PayloadCodec.EncodeInEarSetting(enabled), ct);
    }

    public Task<bool> SetLowLatencyAsync(bool enabled, CancellationToken ct = default)
    {
        State.LowLatencyMode = enabled;
        if (_settings.RememberLowLatencyPerDevice && !string.IsNullOrWhiteSpace(State.MacAddress))
        {
            _settings.SavedLowLatencyByMac[State.MacAddress] = enabled;
        }
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetLatency, PayloadCodec.EncodeLatency(enabled), ct);
    }

    public Task<bool> SetPersonalizedAncAsync(bool enabled, CancellationToken ct = default)
    {
        State.PersonalizedAnc = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetPersonalizedAnc, [enabled ? (byte)1 : (byte)0], ct);
    }

    public Task<bool> SetPersonalSoundProfileAsync(bool enabled, CancellationToken ct = default)
    {
        State.PersonalSoundProfileEnabled = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetMimiEnable, [enabled ? (byte)1 : (byte)0, 0x00], ct);
    }

    public async Task<bool> SetDualConnectionEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        bool prev = State.DualConnectionEnabled;
        bool prevKnown = State.DualConnectionStatusKnown;
        State.DualConnectionEnabled = enabled;
        State.DualConnectionStatusKnown = true;
        if (State.ModelCode is "B172" or "B187")
        {
            AddLog("AUTH", "Note: Toggling Dual Connection may briefly reboot CMF Buds Pro 2.", "");
        }
        NotifyStateChanged();
        bool ok = await SendWriteAsync(NothingCommands.SetDualEnable, [enabled ? (byte)1 : (byte)0], ct).ConfigureAwait(false);
        if (!ok)
        {
            State.DualConnectionEnabled = prev;
            State.DualConnectionStatusKnown = prevKnown;
            NotifyStateChanged();
            return false;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(350, CancellationToken.None).ConfigureAwait(false);
                if (_transport?.IsConnected == true)
                {
                    await SendReadAsync(NothingCommands.ReadDualEnable, CancellationToken.None).ConfigureAwait(false);
                    await Task.Delay(80, CancellationToken.None).ConfigureAwait(false);
                    await RequestDualListAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch
            {
                // Ignore if device is rebooting after dual-connection toggle.
            }
        });
        return true;
    }

    public async Task<bool> SetDualDeviceConnectedAsync(string macAddress, bool connect, CancellationToken ct = default)
    {
        bool ok = await SendWriteAsync(NothingCommands.SetDualConnect, PayloadCodec.EncodeDualConnect(connect, macAddress), ct).ConfigureAwait(false);
        if (ok)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(400, CancellationToken.None).ConfigureAwait(false);
                    if (_transport?.IsConnected == true)
                    {
                        await RequestDualListAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                }
                catch
                {
                    // Ignore transient disconnect while switching hosts.
                }
            });
        }
        return ok;
    }

    public Task<bool> RequestDualListAsync(CancellationToken ct = default)
    {
        lock (_dualLock)
        {
            _dualStaging.Clear();
            _dualListRequests = 1;
        }
        return SendReadAsync(NothingCommands.ReadDualList, [0x00], ct);
    }

    private Task<bool> RequestNextDualListPageAsync(int offset)
        => SendReadAsync(NothingCommands.ReadDualList, [(byte)(offset & 0xFF)], CancellationToken.None);

    private void ResetDualState()
    {
        lock (_dualLock)
        {
            _dualStaging.Clear();
            _dualListRequests = 0;
        }
        State.DualConnectionEnabled = false;
        State.DualConnectionStatusKnown = false;
        State.DualDevices = [];
    }

    public Task<bool> SetCaseLedAsync(bool enabled, CancellationToken ct = default)
    {
        State.CaseLedEnabled = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetLedCaseColor, [enabled ? (byte)1 : (byte)0], ct);
    }

    public Task<bool> SetSuperMicAsync(bool enabled, CancellationToken ct = default)
    {
        State.SuperMicEnabled = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetSuperMicEnable, [enabled ? (byte)1 : (byte)0], ct);
    }

    public Task<bool> SetCallTransparencyAsync(bool enabled, CancellationToken ct = default)
    {
        State.CallTransparencyEnabled = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetCallTransparency, [enabled ? (byte)1 : (byte)0], ct);
    }

    public Task<bool> SetWalkieTalkieAsync(bool enabled, CancellationToken ct = default)
    {
        State.WalkieTalkieEnabled = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetWalkieTalkieMode, [enabled ? (byte)1 : (byte)0], ct);
    }

    public Task<bool> SetLongPowerModeAsync(bool enabled, CancellationToken ct = default)
    {
        State.LongPowerModeEnabled = enabled;
        NotifyStateChanged();
        return SendWriteAsync(NothingCommands.SetLongPowerMode, [enabled ? (byte)1 : (byte)0], ct);
    }

    public async Task<bool> RingAsync(string target, bool start, CancellationToken ct = default)
    {
        bool isHeadphone = string.Equals(target, "headphone", StringComparison.OrdinalIgnoreCase);
        bool isLeft = string.Equals(target, "left", StringComparison.OrdinalIgnoreCase);
        bool prevLeft = State.IsRingingLeft;
        bool prevRight = State.IsRingingRight;
        bool prevHp = State.IsRingingHeadphone;

        if (isHeadphone)
        {
            State.IsRingingHeadphone = start;
        }
        else if (isLeft)
        {
            State.IsRingingLeft = start;
        }
        else
        {
            State.IsRingingRight = start;
        }
        NotifyStateChanged();

        byte[] payload = PayloadCodec.EncodeRingBuds(State.Profile, start, isLeft);
        bool ok = await SendWriteAsync(NothingCommands.SetRingBuds, payload, ct).ConfigureAwait(false);
        if (!ok)
        {
            if (_transport?.IsConnected == true)
            {
                State.IsRingingLeft = prevLeft;
                State.IsRingingRight = prevRight;
                State.IsRingingHeadphone = prevHp;
                AddLog("WARN", $"Ring command not acknowledged (target={target}, start={start}, model={State.ModelCode})", Convert.ToHexString(payload));
                NotifyStateChanged();
            }
            return false;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(250, CancellationToken.None).ConfigureAwait(false);
                if (_transport?.IsConnected == true)
                {
                    await SendReadAsync(NothingCommands.ReadFindState, CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch
            {
                // Best-effort state confirmation.
            }
        });
        return true;
    }

    public Task<bool> SendReadAsync(ushort command, CancellationToken ct = default)
        => SendReadAsync(command, [], ct);

    public async Task<bool> SendReadAsync(ushort command, byte[] payload, CancellationToken ct = default)
    {
        if (_transport is null || !_transport.IsConnected)
        {
            return false;
        }
        byte seq = _codec.NextSequence();
        byte[] frame = FrameCodec.Encode(command, seq, payload);
        string extra = payload.Length > 0 ? $" payload={Convert.ToHexString(payload)}" : "";
        AddLog("TX", $"READ 0x{command:X4} (seq={seq}{extra})", Convert.ToHexString(frame));
        await _transport.SendAsync(frame, ct).ConfigureAwait(false);
        return true;
    }

    private Task<bool> SendWriteAsync(ushort command, byte[] payload, CancellationToken ct = default)
    {
        if (_transport is null || !_transport.IsConnected)
        {
            return Task.FromResult(false);
        }
        return _setQueue.EnqueueAsync(command, payload, ct);
    }

    private async Task SendWriteFrameRawAsync(ushort command, byte seq, byte[] payload)
    {
        if (_transport is null || !_transport.IsConnected)
        {
            return;
        }
        byte[] frame = FrameCodec.Encode(command, seq, payload);
        AddLog("TX", $"SET 0x{command:X4} (seq={seq}, len={payload.Length})", Convert.ToHexString(frame));
        await _transport.SendAsync(frame).ConfigureAwait(false);
    }

    private async Task RunInitialHandshakeAsync(CancellationToken ct)
    {
        // 1. Query Model ID (preferred over SKU) + Serial + Firmware first for instant detection
        await SendReadAsync(NothingCommands.ReadModelId, ct).ConfigureAwait(false);
        await Task.Delay(50, ct).ConfigureAwait(false);
        await SendReadAsync(NothingCommands.ReadSerial, ct).ConfigureAwait(false);
        await Task.Delay(50, ct).ConfigureAwait(false);
        await SendReadAsync(NothingCommands.ReadFirmware, ct).ConfigureAwait(false);
        await Task.Delay(50, ct).ConfigureAwait(false);

        // 2. Read all supported controls immediately (don't block behind a write ACK)
        await RefreshAllAsync(ct).ConfigureAwait(false);

        // 3. Sync UTC time like the official Nothing X client
        _ = await SendWriteAsync(NothingCommands.SetUtcTime, PayloadCodec.EncodeUtcTime(DateTimeOffset.UtcNow), ct).ConfigureAwait(false);

        // 4. Re-apply remembered per-device low latency if configured (inspired by ear-tray)
        if (_settings.RememberLowLatencyPerDevice &&
            _settings.SavedLowLatencyByMac.TryGetValue(State.MacAddress, out bool savedLatency) &&
            savedLatency != State.LowLatencyMode)
        {
            await SetLowLatencyAsync(savedLatency, ct).ConfigureAwait(false);
        }
    }

    private void OnBytesReceived(byte[] chunk)
    {
        int prevDrops = _codec.DroppedFrames;
        int prevCrc = _codec.CrcMismatchCount;
        var frames = _codec.Feed(chunk);
        if (frames.Count == 0 && _transport is { IsSimulated: false })
        {
            string preview = Convert.ToHexString(chunk.AsSpan(0, Math.Min(chunk.Length, 48)));
            AddLog("WARN", $"Received {chunk.Length}B raw (dropped+={_codec.DroppedFrames - prevDrops}, crcErr+={_codec.CrcMismatchCount - prevCrc})", preview);
        }
        else if (_codec.CrcMismatchCount > prevCrc)
        {
            AddLog("WARN", $"Frame CRC mismatch count increased to {_codec.CrcMismatchCount}", "");
        }
        foreach (var frame in frames)
        {
            HandleFrame(frame);
        }
    }

    private void HandleFrame(EarFrame frame)
    {
        string direction = NothingCommands.IsAckCommand(frame.Command) ? "ACK"
            : (frame.Command & 0xF000) == 0xE000 || (frame.Command & 0xF000) == 0x6000 ? "PUSH"
            : "RX";
        string crcNote = frame.UsedPayloadOnlyCrc ? " [payload-CRC]" : (!frame.HasCrc ? " [no-CRC]" : "");
        AddLog(direction, $"{frame.ToHexSummary()}{crcNote}", Convert.ToHexString(frame.Payload));

        if (NothingCommands.IsAckCommand(frame.Command))
        {
            _setQueue.TryCompleteAck(frame);
            return;
        }

        // Empty payload indicates unsupported command on this model — never crash.
        if (frame.Payload.Length == 0)
        {
            if (frame.CanonicalCommand == NothingCommands.ReadDualEnable)
            {
                AddLog("WARN", "Empty 0x4027 reply — earbuds did not report Dual Connection status.", "");
            }
            return;
        }

        bool changed = true;
        switch (frame.CanonicalCommand)
        {
            case NothingCommands.ReadModelId:
            {
                string? code = PayloadCodec.DecodeModelId(frame.Payload);
                if (code is not null)
                {
                    State.ModelCode = code;
                    State.Profile = DeviceCatalog.Resolve(code, State.SerialNumber, State.DeviceName);
                    State.ProfileId = State.Profile.Id;
                }
                break;
            }
            case NothingCommands.ReadSerial:
            {
                string? sn = PayloadCodec.DecodeSerialNumber(frame.Payload);
                if (sn is not null)
                {
                    State.SerialNumber = sn;
                    State.Profile = DeviceCatalog.Resolve(
                        State.ModelCode == "UNKNOWN" ? null : State.ModelCode,
                        sn,
                        State.DeviceName);
                    State.ProfileId = State.Profile.Id;
                }
                break;
            }
            case NothingCommands.ReadFirmware:
                State.FirmwareVersion = PayloadCodec.DecodeFirmwareVersion(frame.Payload);
                break;
            case NothingCommands.ReadBattery:
            case NothingCommands.PushBattery:
                State.Battery = PayloadCodec.DecodeBattery(frame.Payload);
                break;
            case NothingCommands.ReadAnc:
            case NothingCommands.PushAnc:
            {
                var anc = PayloadCodec.DecodeAnc(frame.Payload);
                if (anc is not null)
                {
                    State.AncMode = anc.Value.Mode;
                    State.AncStrength = anc.Value.Strength;
                }
                break;
            }
            case NothingCommands.ReadEqPreset:
            case NothingCommands.ReadListeningMode:
            {
                int? idx = PayloadCodec.DecodeEqPreset(frame.Payload);
                if (idx is not null) State.EqPresetIndex = idx.Value;
                break;
            }
            case NothingCommands.ReadPersonalizedAnc:
                State.PersonalizedAnc = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.PersonalizedAnc;
                break;
            case NothingCommands.ReadMimiEnable:
                State.PersonalSoundProfileEnabled = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.PersonalSoundProfileEnabled;
                break;
            case NothingCommands.ReadSoundProfileId:
                State.SoundProfileId = PayloadCodec.DecodeSoundProfileId(frame.Payload);
                break;
            case NothingCommands.ReadLatency:
                State.LowLatencyMode = PayloadCodec.DecodeLatency(frame.Payload) ?? State.LowLatencyMode;
                break;
            case NothingCommands.ReadInEar:
                State.InEarDetection = PayloadCodec.DecodeInEarFromTable(frame.Payload) ?? State.InEarDetection;
                break;
            case NothingCommands.ReadEnhancedBass:
            {
                var bass = PayloadCodec.DecodeEnhancedBass(frame.Payload, State.Profile?.Features.ThreeStageBass == true);
                if (bass is not null)
                {
                    State.BassEnhanceEnabled = bass.Value.Enabled;
                    State.BassEnhanceLevel = bass.Value.Level;
                }
                break;
            }
            case NothingCommands.ReadSpatialAudio:
                State.SpatialAudioMode = PayloadCodec.DecodeSpatialAudio(frame.Payload);
                break;
            case NothingCommands.ReadDualEnable:
            {
                bool? dualOn = PayloadCodec.DecodeDualEnable(frame.Payload);
                if (dualOn is not null)
                {
                    State.DualConnectionEnabled = dualOn.Value;
                    State.DualConnectionStatusKnown = true;
                }
                else
                {
                    AddLog("WARN", $"Unrecognized 0x4027 dual-enable payload (len={frame.Payload.Length})", Convert.ToHexString(frame.Payload));
                }
                break;
            }
            case NothingCommands.PushDualEnable:
            {
                if (frame.Payload.Length == 1 && (frame.Payload[0] is 0x00 or 0x01))
                {
                    State.DualConnectionEnabled = frame.Payload[0] == 0x01;
                    State.DualConnectionStatusKnown = true;
                }
                else
                {
                    changed = false;
                }
                break;
            }
            case NothingCommands.ReadDualList:
            {
                var (pageDevices, reportedCount) = PayloadCodec.DecodeDualListPage(frame.Payload);
                if (reportedCount < 0)
                {
                    AddLog("WARN", $"Unrecognized 0x4028 dual-list payload (len={frame.Payload.Length})", Convert.ToHexString(frame.Payload));
                    break;
                }

                int? nextOffset = null;
                lock (_dualLock)
                {
                    if (_dualListRequests <= 1 && reportedCount == 0 && pageDevices.Count == 0)
                    {
                        _dualStaging.Clear();
                    }

                    bool addedNew = false;
                    foreach (var d in pageDevices)
                    {
                        string key = d.MacAddress.Replace(":", "").Replace("-", "");
                        int idx = _dualStaging.FindIndex(x => string.Equals(x.MacAddress.Replace(":", "").Replace("-", ""), key, StringComparison.OrdinalIgnoreCase));
                        if (idx >= 0)
                        {
                            _dualStaging[idx] = d;
                        }
                        else
                        {
                            _dualStaging.Add(d);
                            addedNew = true;
                        }
                    }

                    State.DualDevices = [.. _dualStaging];
                    if (addedNew && _dualListRequests < MaxDualListPages)
                    {
                        _dualListRequests++;
                        nextOffset = _dualStaging.Count;
                    }
                }

                if (nextOffset is int off && _transport?.IsConnected == true)
                {
                    _ = Task.Run(() => RequestNextDualListPageAsync(off));
                }
                break;
            }
            case NothingCommands.PushDualDeviceEvent:
            {
                var evt = PayloadCodec.DecodeDualDeviceEvent(frame.Payload);
                if (evt is null)
                {
                    AddLog("WARN", $"Unrecognized 0xE00E dual-device event (len={frame.Payload.Length})", Convert.ToHexString(frame.Payload));
                    break;
                }

                bool refreshAll;
                lock (_dualLock)
                {
                    string key = evt.Value.MacAddress.Replace(":", "").Replace("-", "");
                    int idx = _dualStaging.FindIndex(x => string.Equals(x.MacAddress.Replace(":", "").Replace("-", ""), key, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0 && !evt.Value.NeedUpdate)
                    {
                        var existing = _dualStaging[idx];
                        _dualStaging[idx] = existing with { IsConnected = evt.Value.IsConnected };
                        State.DualDevices = [.. _dualStaging];
                        refreshAll = false;
                    }
                    else
                    {
                        refreshAll = true;
                    }
                }

                if (refreshAll && _transport?.IsConnected == true)
                {
                    _ = Task.Run(() => RequestDualListAsync(CancellationToken.None));
                }
                break;
            }
            case NothingCommands.ReadCustomEq:
            {
                var eq = PayloadCodec.DecodeCustomEq(frame.Payload);
                if (eq is not null)
                {
                    State.CustomBass = eq.Value.Bass;
                    State.CustomMid = eq.Value.Mid;
                    State.CustomTreble = eq.Value.Treble;
                }
                break;
            }
            case NothingCommands.ReadAdvancedEqStatus:
                State.AdvancedEqEnabled = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.AdvancedEqEnabled;
                break;
            case NothingCommands.ReadAdvancedEqBands:
            {
                var bands = PayloadCodec.DecodeAdvancedEqBands(frame.Payload);
                if (bands.Count > 0) State.AdvancedEqBands = bands;
                break;
            }
            case NothingCommands.ReadLedCaseColor:
                State.CaseLedEnabled = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.CaseLedEnabled;
                break;
            case NothingCommands.ReadSuperMicEnable:
                State.SuperMicEnabled = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.SuperMicEnabled;
                break;
            case NothingCommands.ReadCallTransparency:
                State.CallTransparencyEnabled = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.CallTransparencyEnabled;
                break;
            case NothingCommands.ReadWalkieTalkieMode:
                State.WalkieTalkieEnabled = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.WalkieTalkieEnabled;
                break;
            case NothingCommands.ReadLongPowerMode:
                State.LongPowerModeEnabled = PayloadCodec.DecodeBooleanByte(frame.Payload) ?? State.LongPowerModeEnabled;
                break;
            case NothingCommands.ReadGestures:
                State.Gestures = PayloadCodec.DecodeGestures(frame.Payload);
                break;
            case NothingCommands.ReadFindState:
            {
                var find = PayloadCodec.DecodeFindState(frame.Payload);
                if (find is not null)
                {
                    if (find.Value.Left.HasValue) State.IsRingingLeft = find.Value.Left.Value;
                    if (find.Value.Right.HasValue) State.IsRingingRight = find.Value.Right.Value;
                    if (find.Value.Headphone.HasValue) State.IsRingingHeadphone = find.Value.Headphone.Value;
                }
                else
                {
                    AddLog("WARN", $"Unrecognized 0x4002 find-state payload (len={frame.Payload.Length})", Convert.ToHexString(frame.Payload));
                }
                break;
            }
            default:
                changed = false;
                break;
        }

        if (changed)
        {
            State.LastUpdated = DateTimeOffset.UtcNow;
            NotifyStateChanged();
        }
    }

    private void StartPolling()
    {
        StopPolling();
        int intervalSec = Math.Clamp(_settings.BatteryPollSeconds, 5, 300);
        _pollCts = new CancellationTokenSource();
        var token = _pollCts.Token;

        _pollTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSec));
            try
            {
                while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    if (_transport?.IsConnected == true)
                    {
                        await SendReadAsync(NothingCommands.ReadBattery, token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on disconnect.
            }
        }, token);
    }

    private void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
        _pollTask = null;
    }

    private void OnTransportDisconnected(string reason)
    {
        StopPolling();
        _setQueue.CancelPending();
        MarkDisconnected(reason);
    }

    private void OnTransportDiagnostic(string direction, string message)
        => AddLog(direction, message, "");

    private void MarkDisconnected(string reason)
    {
        AddLog("CLOSE", reason, "");
        State.IsConnected = false;
        State.ConnectionStatus = reason;
        State.Battery = BatteryState.Empty;
        State.IsRingingLeft = false;
        State.IsRingingRight = false;
        State.IsRingingHeadphone = false;
        ResetDualState();
        NotifyStateChanged();
    }

    private void AddLog(string direction, string summary, string hex)
    {
        var entry = new PacketLogEntry(DateTimeOffset.Now, direction, summary, hex);
        lock (_logLock)
        {
            _logs.AddLast(entry);
            while (_logs.Count > MaxPacketLogs)
            {
                _logs.RemoveFirst();
            }
        }
        LogAdded?.Invoke(entry);
    }

    private void NotifyStateChanged()
        => StateChanged?.Invoke(State);

    public async ValueTask DisposeAsync()
    {
        StopPolling();
        _setQueue.Dispose();
        if (_transport is not null)
        {
            await _transport.DisposeAsync().ConfigureAwait(false);
        }
        _connectLock.Dispose();
    }
}
