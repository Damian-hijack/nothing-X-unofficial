using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using NothingX.Core.Protocol;
using NothingX.Core.Transport;
using Forms = System.Windows.Forms;

namespace NothingX.App;

/// <summary>
/// Windows System Tray manager using crisp monochrome "Dual Solid Mini-Buds" (Option 17)
/// vector icons that blend natively with Windows 11 taskbar glyphs and auto-adapt to
/// Dark/Light taskbar themes, paired with the frameless Nothing OS WPF flyout.
/// </summary>
public sealed class TrayManager : IDisposable
{
    private enum BudVisual
    {
        Disconnected,
        Normal,
        Low
    }

    private readonly record struct TrayIconKey(bool LightTaskbar, BudVisual Left, BudVisual Right, bool ShowConnectedDot);

    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly TrayPopupWindow _popup;
    private readonly Action _showWindow;
    private readonly Icon _fallbackIcon;
    private readonly Dictionary<TrayIconKey, Icon> _iconCache = new();
    private DeviceStateSnapshot _lastState;
    private DateTime _suppressToggleUntil = DateTime.MinValue;
    private bool _isLightTaskbar;
    private bool _disposed;

    public TrayManager(NothingDeviceSession session, Action showWindow, Action exitApp, string initialTheme = "dark")
    {
        _showWindow = showWindow;
        _lastState = session.State;
        _isLightTaskbar = ReadTaskbarIsLight();
        _fallbackIcon = LoadEmbeddedAppIcon();

        _popup = new TrayPopupWindow(session, showWindow, exitApp, initialTheme);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = GetOrCreateIcon(ResolveIconKey(session.State)),
            Text = "Nothing X — Disconnected",
            Visible = true
        };

        _notifyIcon.MouseUp += NotifyIcon_MouseUp;
        _notifyIcon.DoubleClick += NotifyIcon_DoubleClick;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        Update(session.State);
    }

    public void Update(DeviceStateSnapshot state)
    {
        if (_disposed) return;
        _lastState = state;
        UpdateTooltip(state);
        _notifyIcon.Icon = GetOrCreateIcon(ResolveIconKey(state));
        _popup.UpdateState(state);
    }

    public void UpdateTheme(string theme)
    {
        if (_disposed) return;
        bool light = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);
        _popup.ApplyTheme(light);

        // Re-check the Windows taskbar theme in case it changed alongside the app theme.
        RefreshTaskbarTheme();
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_disposed || e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color))
        {
            return;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.HasShutdownStarted)
        {
            _ = dispatcher.BeginInvoke(RefreshTaskbarTheme);
        }
    }

    private void RefreshTaskbarTheme()
    {
        if (_disposed) return;
        bool light = ReadTaskbarIsLight();
        if (light == _isLightTaskbar) return;
        _isLightTaskbar = light;
        _notifyIcon.Icon = GetOrCreateIcon(ResolveIconKey(_lastState));
    }

    private void NotifyIcon_MouseUp(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button is not (Forms.MouseButtons.Left or Forms.MouseButtons.Right))
        {
            return;
        }
        if (DateTime.UtcNow < _suppressToggleUntil)
        {
            return;
        }

        // If outside-click dismissal just hid the popup on this very click, do not re-open it.
        if (_popup.IsVisible || (DateTime.UtcNow - _popup.LastHiddenUtc).TotalMilliseconds < 180)
        {
            _popup.HidePopup();
            return;
        }

        _popup.ShowNearCursor();
    }

    private void NotifyIcon_DoubleClick(object? sender, EventArgs e)
    {
        _suppressToggleUntil = DateTime.UtcNow.AddMilliseconds(350);
        _popup.HidePopup();
        _showWindow();
    }

    private TrayIconKey ResolveIconKey(DeviceStateSnapshot state)
    {
        if (!state.IsConnected)
        {
            return new TrayIconKey(_isLightTaskbar, BudVisual.Disconnected, BudVisual.Disconnected, ShowConnectedDot: false);
        }

        if (state.Battery.Stereo.Connected)
        {
            BudVisual v = state.Battery.Stereo.Level <= 20 ? BudVisual.Low : BudVisual.Normal;
            return new TrayIconKey(_isLightTaskbar, v, v, ShowConnectedDot: v == BudVisual.Normal);
        }

        // Before the initial 0x4007 battery reply arrives, show both buds connected.
        if (!state.Battery.Left.Connected && !state.Battery.Right.Connected)
        {
            return new TrayIconKey(_isLightTaskbar, BudVisual.Normal, BudVisual.Normal, ShowConnectedDot: true);
        }

        BudVisual left = !state.Battery.Left.Connected
            ? BudVisual.Disconnected
            : state.Battery.Left.Level <= 20 ? BudVisual.Low : BudVisual.Normal;
        BudVisual right = !state.Battery.Right.Connected
            ? BudVisual.Disconnected
            : state.Battery.Right.Level <= 20 ? BudVisual.Low : BudVisual.Normal;

        bool showDot = left != BudVisual.Low && right != BudVisual.Low;
        return new TrayIconKey(_isLightTaskbar, left, right, showDot);
    }

    private Icon GetOrCreateIcon(TrayIconKey key)
    {
        if (_iconCache.TryGetValue(key, out Icon? cached))
        {
            return cached;
        }

        Icon icon = BuildDualMiniBudsIcon(key);
        _iconCache[key] = icon;
        return icon;
    }

    private Icon BuildDualMiniBudsIcon(TrayIconKey key)
    {
        try
        {
            int size = Math.Clamp(Forms.SystemInformation.SmallIconSize.Width, 16, 64);
            float scale = size / 24f;

            using var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;

                bool allIdle = key.Left == BudVisual.Disconnected && key.Right == BudVisual.Disconnected;
                Color baseColor = key.LightTaskbar
                    ? Color.FromArgb(24, 24, 27)
                    : Color.FromArgb(255, 255, 255);
                Color dimColor = allIdle
                    ? Color.FromArgb(150, baseColor.R, baseColor.G, baseColor.B)
                    : Color.FromArgb(98, baseColor.R, baseColor.G, baseColor.B);
                Color amber = Color.FromArgb(245, 165, 36);
                Color red = Color.FromArgb(224, 36, 45);

                using var leftPath = CreateMiniBudPath(scale, mirroredRight: false);
                using var rightPath = CreateMiniBudPath(scale, mirroredRight: true);
                using var leftBrush = new SolidBrush(ResolveBudColor(key.Left, baseColor, dimColor, amber));
                using var rightBrush = new SolidBrush(ResolveBudColor(key.Right, baseColor, dimColor, amber));

                g.FillPath(leftBrush, leftPath);
                g.FillPath(rightBrush, rightPath);

                if (key.ShowConnectedDot)
                {
                    float r = 1.8f * scale;
                    float cx = 12f * scale;
                    float cy = 19.8f * scale;
                    using var dotBrush = new SolidBrush(red);
                    g.FillEllipse(dotBrush, cx - r, cy - r, r * 2f, r * 2f);
                }
            }

            nint hIcon = bmp.GetHicon();
            try
            {
                using var temp = Icon.FromHandle(hIcon);
                return (Icon)temp.Clone();
            }
            finally
            {
                _ = DestroyIcon(hIcon);
            }
        }
        catch
        {
            return (Icon)_fallbackIcon.Clone();
        }
    }

    private static Color ResolveBudColor(BudVisual state, Color normal, Color dimmed, Color amber) => state switch
    {
        BudVisual.Low => amber,
        BudVisual.Disconnected => dimmed,
        _ => normal
    };

    /// <summary>
    /// Exact vector geometry matching Option 17 ("Dual Solid Mini-Buds") in a 24×24 viewBox.
    /// </summary>
    private static GraphicsPath CreateMiniBudPath(float s, bool mirroredRight)
    {
        float X(float x) => (mirroredRight ? 24f - x : x) * s;
        float Y(float y) => y * s;

        var path = new GraphicsPath();
        path.AddBezier(X(8.8f), Y(5.2f), X(6.7f), Y(5.2f), X(5.0f), Y(6.9f), X(5.0f), Y(9.0f));
        path.AddBezier(X(5.0f), Y(9.0f), X(5.0f), Y(10.4f), X(5.8f), Y(11.6f), X(6.9f), Y(12.2f));
        path.AddLine(X(6.9f), Y(12.2f), X(6.9f), Y(18.0f));

        if (!mirroredRight)
        {
            path.AddArc(6.9f * s, 16.5f * s, 3.0f * s, 3.0f * s, 180f, -180f);
        }
        else
        {
            path.AddArc(14.1f * s, 16.5f * s, 3.0f * s, 3.0f * s, 0f, 180f);
        }

        path.AddLine(X(9.9f), Y(18.0f), X(9.9f), Y(12.6f));
        path.AddBezier(X(9.9f), Y(12.6f), X(10.7f), Y(12.2f), X(11.2f), Y(11.4f), X(11.2f), Y(10.4f));
        path.AddBezier(X(11.2f), Y(10.4f), X(11.2f), Y(7.5f), X(10.2f), Y(5.2f), X(8.8f), Y(5.2f));
        path.CloseFigure();
        return path;
    }

    private static bool ReadTaskbarIsLight()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                writable: false);
            return key?.GetValue("SystemUsesLightTheme") is int val && val == 1;
        }
        catch
        {
            return false;
        }
    }

    private void UpdateTooltip(DeviceStateSnapshot state)
    {
        string tip = state.IsConnected
            ? state.Battery.Stereo.Connected
                ? $"{state.DeviceName}: {state.Battery.Stereo.Level}% | {state.AncMode}"
                : $"{state.DeviceName}\nL:{Fmt(state.Battery.Left)} R:{Fmt(state.Battery.Right)} C:{Fmt(state.Battery.Case)}"
            : "Nothing X — Disconnected";

        // Windows NotifyIcon tooltip limit is 63 chars on older builds.
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    private static string Fmt(BatteryUnit unit)
        => unit.Connected ? $"{unit.Level}%{(unit.IsCharging ? "⚡" : "")}" : "—";

    private static Icon LoadEmbeddedAppIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using Stream? stream = asm.GetManifestResourceStream("Assets/app.ico");
            if (stream is not null)
            {
                return new Icon(stream, Forms.SystemInformation.SmallIconSize);
            }
        }
        catch
        {
            // Fall back to executable associated icon or system icon.
        }

        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                var associated = Icon.ExtractAssociatedIcon(exePath);
                if (associated is not null) return associated;
            }
        }
        catch
        {
            // Ignore extraction errors.
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.MouseUp -= NotifyIcon_MouseUp;
        _notifyIcon.DoubleClick -= NotifyIcon_DoubleClick;
        _notifyIcon.Dispose();
        _popup.ShutdownClose();

        foreach (Icon icon in _iconCache.Values)
        {
            icon.Dispose();
        }
        _iconCache.Clear();
        _fallbackIcon.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(nint hIcon);
}
