using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using NothingX.Bluetooth.Windows;
using NothingX.Core.Bridge;
using NothingX.Core.Protocol;
using NothingX.Core.Settings;
using NothingX.Core.Transport;

namespace NothingX.App;

public partial class MainWindow : Window
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const int WmNcLButtonDown = 0x00A1;
    private const int WmNcLButtonDblClk = 0x00A3;
    private const int WmSysCommand = 0x0112;
    private const long ScMaximize = 0xF030;
    private const int GwlStyle = -16;
    private const int WsMaximizeBox = 0x00010000;
    private const nint HtCaption = 0x0002;
    private const int VkLButton = 0x01;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpDoNotRound = 1;
    private const int DwmwcpRound = 2;
    private static readonly string AppVersion = ResolveAppVersion();
#if DEVELOPER_BUILD
    private const bool IsDeveloperBuild = true;
#else
    private const bool IsDeveloperBuild = false;
#endif

    private readonly AppSettings _settings;
    private readonly string _dataDir;
    private readonly bool _portableMode;
    private readonly Action<string, Exception>? _logError;
    private readonly NothingDeviceSession _session;
    private readonly AppBridgeHandler _bridge;
    private TrayManager? _tray;
    private CancellationTokenSource? _monitorCts;
    private bool _allowClose;
    private bool _webViewReady;
    private bool _webViewInitialized;
    private bool _btMonitorStarted;
    private bool _autoConnecting;
    private string _lastFailedMac = "";
    private int _addrInUseAttempts;
    private string _lastLoggedAutoErr = "";
    private DateTimeOffset _nextRetryAt = DateTimeOffset.MinValue;
    private nint _hwnd;

    public MainWindow(AppSettings settings, string dataDir, bool portableMode, Action<string, Exception>? logError = null)
    {
        InitializeComponent();

        _settings = settings;
        _dataDir = dataDir;
        _portableMode = portableMode;
        _logError = logError;

        _session = new NothingDeviceSession(_settings);
        _session.AttachTransport(CreateTransport(_settings.SimulatorMode));
        _session.StateChanged += OnStateChanged;
        _session.LogAdded += OnLogAdded;

        _bridge = new AppBridgeHandler(
            _session,
            _settings,
            _dataDir,
            CreateTransport,
            enabled => StartupManager.SetEnabled(enabled, installedMode: !_portableMode),
            ApplyWindowTheme,
            OpenWindowsBluetoothSettings);

        try
        {
            _tray = new TrayManager(_session, RestoreFromTray, () =>
            {
                ForceClose();
                System.Windows.Application.Current.Shutdown();
            }, _settings.Theme);
        }
        catch (Exception ex)
        {
            _logError?.Invoke("TrayManager.Init", ex);
        }

        SourceInitialized += MainWindow_SourceInitialized;
        StateChanged += MainWindow_StateChanged;
        ApplyWindowTheme(_settings.Theme);
        Loaded += MainWindow_Loaded;

        // Start live Bluetooth detection immediately so the system tray updates even when launched minimized.
        StartBluetoothAutoConnect();
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        DisableMaximizeBox(_hwnd);
        ApplyDwmAttributes(string.Equals(_settings.Theme, "light", StringComparison.OrdinalIgnoreCase));
        UpdateWindowFrameForState();
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
            return;
        }
        UpdateWindowFrameForState();
        PushWindowState();
    }

    private static string ResolveAppVersion()
    {
        var v = typeof(MainWindow).Assembly.GetName().Version;
        return v is null ? "1.3.8" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
    }

    private void UpdateWindowFrameForState()
    {
        WindowFrameBorder.BorderThickness = new Thickness(1);
        WebView.Margin = new Thickness(4);
        ApplyDwmAttributes(string.Equals(_settings.Theme, "light", StringComparison.OrdinalIgnoreCase));
    }

    private void PushWindowState()
    {
        if (!_webViewReady || _allowClose || Dispatcher.HasShutdownStarted) return;
        string json = JsonSerializer.Serialize(new
        {
            type = "windowState",
            data = new
            {
                isMaximized = false,
                isPortable = _portableMode,
                isDeveloper = IsDeveloperBuild,
                appVersion = AppVersion
            }
        }, AppBridgeHandler.JsonOptions);
        PostJsonToWebView(json);
    }

    private INothingTransport CreateTransport(bool simulated)
        => simulated
            ? new SimulatedNothingDevice(_settings.PreferredSimulatorModelId)
            : new WinRtRfcommTransport();

    private void StartBluetoothAutoConnect()
    {
        if (_btMonitorStarted) return;
        _btMonitorStarted = true;
        if (_settings.AutoConnect)
        {
            _ = AutoConnectAsync(logIdle: true);
        }
        StartBluetoothMonitor();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            FitToWorkArea();
            if (!_webViewInitialized)
            {
                _webViewInitialized = true;
                try
                {
                    await InitializeWebViewAsync();
                }
                catch
                {
                    _webViewInitialized = false;
                    throw;
                }
            }
            StartBluetoothAutoConnect();
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            _logError?.Invoke("WebView2RuntimeNotFound", ex);
            System.Windows.MessageBox.Show(
                "Microsoft Edge WebView2 Runtime is required to display the Nothing X interface, but it was not found on this PC.\n\n" +
                "Please install the Evergreen Bootstrapper from:\nhttps://developer.microsoft.com/microsoft-edge/webview2/",
                "Nothing X — WebView2 Runtime Missing",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            _logError?.Invoke("MainWindow_Loaded", ex);
            System.Windows.MessageBox.Show(
                $"Nothing X could not initialize its interface:\n\n{ex.Message}",
                "Nothing X — Initialization Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void StartBluetoothMonitor()
    {
        _monitorCts?.Cancel();
        _monitorCts?.Dispose();
        _monitorCts = new CancellationTokenSource();
        var ct = _monitorCts.Token;

        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
            try
            {
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    if (_allowClose || !_settings.AutoConnect || _settings.SimulatorMode || _session.State.IsConnected || _session.IsConnecting)
                    {
                        continue;
                    }

                    // Do not spam Bluetooth SDP discovery while cooling down from WSAEADDRINUSE.
                    if (!string.IsNullOrEmpty(_lastFailedMac) && DateTimeOffset.UtcNow < _nextRetryAt)
                    {
                        if (_addrInUseAttempts > 0)
                        {
                            int secsLeft = Math.Max(1, (int)Math.Ceiling((_nextRetryAt - DateTimeOffset.UtcNow).TotalSeconds));
                            _session.SetConnectionStatus($"SPP busy (phone/other app) · retrying in {secsLeft}s");
                        }
                        continue;
                    }

                    await AutoConnectAsync(logIdle: false).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Shutdown
            }
        }, ct);
    }

    private void FitToWorkArea()
    {
        var work = SystemParameters.WorkArea;
        if (Width > work.Width - 20) Width = Math.Max(MinWidth, work.Width - 20);
        if (Height > work.Height - 20) Height = Math.Max(MinHeight, work.Height - 20);
        Left = work.Left + Math.Max(0, (work.Width - Width) / 2);
        Top = work.Top + Math.Max(0, (work.Height - Height) / 2);
    }

    private async Task InitializeWebViewAsync()
    {
        string userDataFolder = Path.Combine(_dataDir, "webview2");
        Directory.CreateDirectory(userDataFolder);
        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
        await WebView.EnsureCoreWebView2Async(env);

        var core = WebView.CoreWebView2;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsWebMessageEnabled = true;

        // Works even when distributed as a single standalone EXE with no companion WebAssets folder.
        string assetsDir = WebAssetExtractor.ResolveAssetsDirectory(_dataDir);
        core.SetVirtualHostNameToFolderMapping(
            "nothingx.local",
            assetsDir,
            CoreWebView2HostResourceAccessKind.Allow);

        core.WebMessageReceived += Core_WebMessageReceived;
        core.NavigationCompleted += (_, _) => PushWindowState();
        core.Navigate("https://nothingx.local/index.html");
        _webViewReady = true;
    }

    private async void Core_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            string raw;
            try
            {
                raw = e.TryGetWebMessageAsString();
            }
            catch
            {
                raw = e.WebMessageAsJson;
            }

            if (TryHandleWindowAction(raw))
            {
                return;
            }

            BridgeResponse response = await _bridge.HandleAsync(raw);
            if (response.Ok && raw.Contains("\"connect\"", StringComparison.OrdinalIgnoreCase))
            {
                _lastFailedMac = "";
                _addrInUseAttempts = 0;
                _lastLoggedAutoErr = "";
                _nextRetryAt = DateTimeOffset.MinValue;
            }
            string json = JsonSerializer.Serialize(new
            {
                type = "response",
                id = response.Id,
                ok = response.Ok,
                data = response.Data,
                error = response.Error
            }, AppBridgeHandler.JsonOptions);

            PostJsonToWebView(json);
        }
        catch (Exception ex)
        {
            _logError?.Invoke("Core_WebMessageReceived", ex);
        }
    }

    private bool TryHandleWindowAction(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("action", out var actionProp))
            {
                return false;
            }
            string? action = actionProp.GetString();
            switch (action)
            {
                case "windowMinimize":
                    WindowState = WindowState.Minimized;
                    return true;
                case "windowToggleMaximize":
                    return true;
                case "windowClose":
                    Close();
                    return true;
                case "windowDrag":
                    if (_hwnd != 0 && (GetAsyncKeyState(VkLButton) & 0x8000) != 0)
                    {
                        ReleaseCapture();
                        SendMessage(_hwnd, WmNcLButtonDown, HtCaption, 0);
                    }
                    return true;
                default:
                    return false;
            }
        }
        catch
        {
            return false;
        }
    }

    private void PostJsonToWebView(string json)
    {
        if (_allowClose || Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                if (!_allowClose && _webViewReady && WebView.CoreWebView2 is not null)
                {
                    WebView.CoreWebView2.PostWebMessageAsString(json);
                }
            }
            catch (Exception ex)
            {
                _logError?.Invoke("PostWebMessage", ex);
            }
        });
    }

    private async Task AutoConnectAsync(bool logIdle)
    {
        if (_autoConnecting || _session.IsConnecting) return;
        _autoConnecting = true;
        try
        {
            if (_settings.SimulatorMode)
            {
                var modelId = _settings.PreferredSimulatorModelId;
                await _session.ConnectWithTransportAsync(
                    CreateTransport(true),
                    new PairedDeviceInfo($"sim:{modelId}", "CMF Buds Pro 2", "AA:BB:CC:11:22:33", true, true, true));
                return;
            }

            await using var scanner = CreateTransport(false);
            var devices = await scanner.DiscoverDevicesAsync();
            PairedDeviceInfo? target = devices.FirstOrDefault(d =>
                !string.IsNullOrWhiteSpace(_settings.LastDeviceMac) &&
                d.IsConnected &&
                string.Equals(d.MacAddress, _settings.LastDeviceMac, StringComparison.OrdinalIgnoreCase))
                ?? devices.FirstOrDefault(d => d.SupportsNothingSpp && d.IsConnected)
                ?? devices.FirstOrDefault(d => d.IsConnected && WinRtRfcommTransport.IsLikelyNothingName(d.Name));

            if (target is null)
            {
                _lastFailedMac = "";
                _addrInUseAttempts = 0;
                _lastLoggedAutoErr = "";
                if (logIdle)
                {
                    int connCount = devices.Count(d => d.IsConnected);
                    _session.AddDiagnosticLog("AUTH", $"Live scan: {devices.Count} paired, {connCount} connected in Windows. Waiting for Nothing/CMF earbuds...");
                }
                return;
            }

            if (string.Equals(target.MacAddress, _lastFailedMac, StringComparison.OrdinalIgnoreCase) &&
                DateTimeOffset.UtcNow < _nextRetryAt)
            {
                return;
            }

            _session.AddDiagnosticLog("AUTH", $"Detected connected earbuds: {target.Name} [{target.MacAddress}] (spp={target.SupportsNothingSpp}) — connecting live...");
            try
            {
                await _session.ConnectWithTransportAsync(CreateTransport(false), target).ConfigureAwait(false);
                _lastFailedMac = "";
                _addrInUseAttempts = 0;
                _lastLoggedAutoErr = "";
                _settings.LastDeviceMac = target.MacAddress;
                _settings.LastDeviceName = target.Name;
                _settings.Save(_dataDir);
            }
            catch (Exception connEx)
            {
                _lastFailedMac = target.MacAddress;
                if (WinRtRfcommTransport.IsAddressInUse(connEx))
                {
                    _addrInUseAttempts++;
                    int delaySec = _addrInUseAttempts switch
                    {
                        1 => 6,
                        2 => 10,
                        3 => 15,
                        4 => 20,
                        _ => 30
                    };
                    _nextRetryAt = DateTimeOffset.UtcNow.AddSeconds(delaySec);
                    _session.SetConnectionStatus($"SPP busy (phone/other app) · retrying in {delaySec}s");
                }
                else
                {
                    _addrInUseAttempts = 0;
                    _nextRetryAt = DateTimeOffset.UtcNow.AddSeconds(10);
                }

                string sig = $"{connEx.GetType().Name}:{connEx.HResult}:{NothingDeviceSession.FormatError(connEx)}";
                if (!string.Equals(sig, _lastLoggedAutoErr, StringComparison.Ordinal))
                {
                    _lastLoggedAutoErr = sig;
                    _logError?.Invoke("AutoConnect.Connect", connEx);
                }
            }
        }
        catch (Exception ex)
        {
            _logError?.Invoke("AutoConnectAsync", ex);
            if (logIdle)
            {
                _session.AddDiagnosticLog("WARN", $"Bluetooth auto-detect error: {ex.Message}");
            }
        }
        finally
        {
            _autoConnecting = false;
        }
    }

    private void OnStateChanged(DeviceStateSnapshot state)
    {
        if (_allowClose || Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_allowClose) return;
            try
            {
                _tray?.Update(state);
            }
            catch (Exception ex)
            {
                _logError?.Invoke("Tray.Update", ex);
            }
            if (_webViewReady && WebView.CoreWebView2 is not null)
            {
                try
                {
                    string json = JsonSerializer.Serialize(new { type = "state", data = state }, AppBridgeHandler.JsonOptions);
                    WebView.CoreWebView2.PostWebMessageAsString(json);
                }
                catch (Exception ex)
                {
                    _logError?.Invoke("StatePush", ex);
                }
            }
        });
    }

    private void OnLogAdded(PacketLogEntry entry)
    {
        if (!IsDeveloperBuild || !_webViewReady || _allowClose || Dispatcher.HasShutdownStarted) return;
        string json = JsonSerializer.Serialize(new { type = "log", data = entry }, AppBridgeHandler.JsonOptions);
        PostJsonToWebView(json);
    }

    private void ApplyWindowTheme(string theme)
    {
        bool light = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);
        var bgColor = light
            ? System.Windows.Media.Color.FromRgb(239, 239, 235)
            : System.Windows.Media.Color.FromRgb(5, 5, 6);
        var borderColor = light
            ? System.Windows.Media.Color.FromRgb(207, 207, 200)
            : System.Windows.Media.Color.FromRgb(38, 38, 43);

        var bgBrush = new System.Windows.Media.SolidColorBrush(bgColor);
        Background = bgBrush;
        WindowFrameBorder.Background = bgBrush;
        WindowFrameBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(borderColor);
        WebView.DefaultBackgroundColor = light
            ? System.Drawing.Color.FromArgb(255, 239, 239, 235)
            : System.Drawing.Color.FromArgb(255, 5, 5, 6);

        Title = IsDeveloperBuild
            ? "NOTHING X [DEVELOPER]"
            : (_portableMode ? "NOTHING X [PORTABLE]" : "NOTHING X");
        _tray?.UpdateTheme(theme);
        ApplyDwmAttributes(light);
    }

    private void ApplyDwmAttributes(bool light)
    {
        if (_hwnd == 0) return;
        try
        {
            int dark = light ? 0 : 1;
            _ = DwmSetWindowAttribute(_hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            int corner = WindowState == WindowState.Maximized ? DwmwcpDoNotRound : DwmwcpRound;
            _ = DwmSetWindowAttribute(_hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        }
        catch
        {
            // Older Windows 10 builds ignore DWM corner/dark attributes safely.
        }
    }

    private static void DisableMaximizeBox(nint hwnd)
    {
        if (hwnd == 0) return;
        int style = GetWindowLong(hwnd, GwlStyle);
        if ((style & WsMaximizeBox) != 0)
        {
            _ = SetWindowLong(hwnd, GwlStyle, style & ~WsMaximizeBox);
        }
    }

    private static nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmGetMinMaxInfo)
        {
            WmGetMinMaxInfoHandler(hwnd, lParam);
            handled = true;
        }
        else if (msg == WmSysCommand && ((long)wParam & 0xFFF0) == ScMaximize)
        {
            handled = true;
        }
        else if (msg == WmNcLButtonDblClk && wParam == HtCaption)
        {
            handled = true;
        }
        return 0;
    }

    private static void WmGetMinMaxInfoHandler(nint hwnd, nint lParam)
    {
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        nint monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor != 0)
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var work = info.rcWork;
                var full = info.rcMonitor;
                mmi.ptMaxPosition.X = Math.Abs(work.Left - full.Left);
                mmi.ptMaxPosition.Y = Math.Abs(work.Top - full.Top);
                mmi.ptMaxSize.X = Math.Abs(work.Right - work.Left);
                mmi.ptMaxSize.Y = Math.Abs(work.Bottom - work.Top);
            }
        }
        Marshal.StructureToPtr(mmi, lParam, true);
    }

    private static void OpenWindowsBluetoothSettings()
    {
        Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose && _tray is not null)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    public void ForceClose()
    {
        _allowClose = true;
        _monitorCts?.Cancel();
        _monitorCts?.Dispose();
        _monitorCts = null;
        _tray?.Dispose();
        _tray = null;
        _ = _session.DisposeAsync();
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }
}
