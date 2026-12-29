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
    private readonly TaskbarCreatedWatcher _taskbarWatcher;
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
        _taskbarWatcher = new TaskbarCreatedWatcher(RestoreNotifyIcon);

        Update(session.State);
    }

    private void RestoreNotifyIcon()
    {
        if (_disposed) return;
        try
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Icon = GetOrCreateIcon(ResolveIconKey(_lastState));
            UpdateTooltip(_lastState);
            _notifyIcon.Visible = true;
        }
        catch
        {
            // Ignore transient shell errors while Explorer is restarting.
        }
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
                Color red = Color.FromArgb(255, 36, 46);

                using var leftPath = CreateMiniBudPath(scale, mirroredRight: false);
                using var rightPath = CreateMiniBudPath(scale, mirroredRight: true);
                using var leftBrush = new SolidBrush(ResolveBudColor(key.Left, baseColor, dimColor, amber));
                using var rightBrush = new SolidBrush(ResolveBudColor(key.Right, baseColor, dimColor, amber));

                g.FillPath(leftBrush, leftPath);
                g.FillPath(rightBrush, rightPath);

                if (key.ShowConnectedDot)
                {
                    float r = 2.85f * scale;
                    float cx = 12f * scale;
                    float cy = 20.1f * scale;
                    using var dotBrush = new SolidBrush(red);
                    g.FillEllipse(dotBrush, cx - r, cy - r, r * 2f, r * 2f);
                }
            }

            return CreateDibIconFromBitmap(bmp);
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
    /// Exact vector geometry matching Option 17 ("Dual Solid Mini-Buds") in a 24×24 viewBox,
    /// with stems lifted slightly so the live status dot stays bold and crisp at 16–20 px.
    /// </summary>
    private static GraphicsPath CreateMiniBudPath(float s, bool mirroredRight)
    {
        float X(float x) => (mirroredRight ? 24f - x : x) * s;
        float Y(float y) => y * s;

        var path = new GraphicsPath();
        path.AddBezier(X(8.8f), Y(4.6f), X(6.6f), Y(4.6f), X(4.9f), Y(6.3f), X(4.9f), Y(8.4f));
        path.AddBezier(X(4.9f), Y(8.4f), X(4.9f), Y(9.8f), X(5.7f), Y(11.0f), X(6.9f), Y(11.6f));
        path.AddLine(X(6.9f), Y(11.6f), X(6.9f), Y(16.0f));

        if (!mirroredRight)
        {
            path.AddArc(6.9f * s, 14.5f * s, 3.0f * s, 3.0f * s, 180f, -180f);
        }
        else
        {
            path.AddArc(14.1f * s, 14.5f * s, 3.0f * s, 3.0f * s, 0f, 180f);
        }

        path.AddLine(X(9.9f), Y(16.0f), X(9.9f), Y(12.0f));
        path.AddBezier(X(9.9f), Y(12.0f), X(10.7f), Y(11.6f), X(11.2f), Y(10.8f), X(11.2f), Y(9.8f));
        path.AddBezier(X(11.2f), Y(9.8f), X(11.2f), Y(6.9f), X(10.2f), Y(4.6f), X(8.8f), Y(4.6f));
        path.CloseFigure();
        return path;
    }

    /// <summary>
    /// Encodes a 32-bit BGRA bitmap into a lossless Windows-spec DIB ICO (planes=1, bpp=32,
    /// bottom-up XOR + 1-bit AND mask) so NotifyIcon keeps full anti-aliased RGBA alpha
    /// instead of losing edge clarity through Bitmap.GetHicon().
    /// </summary>
    private static Icon CreateDibIconFromBitmap(Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        byte[] src;
        try
        {
            src = new byte[Math.Abs(data.Stride) * h];
            Marshal.Copy(data.Scan0, src, 0, src.Length);
        }
        finally
        {
            bmp.UnlockBits(data);
        }

        int stride = data.Stride;
        int xorLen = w * h * 4;
        int andRowBytes = ((w + 31) / 32) * 4;
        int andLen = andRowBytes * h;
        byte[] xor = new byte[xorLen];
        byte[] andMask = new byte[andLen];

        int dst = 0;
        for (int y = h - 1; y >= 0; y--)
        {
            int srcRow = y * stride;
            int andRow = (h - 1 - y) * andRowBytes;
            for (int x = 0; x < w; x++)
            {
                int si = srcRow + (x * 4);
                byte b = src[si];
                byte g = src[si + 1];
                byte r = src[si + 2];
                byte a = src[si + 3];
                if (a == 0)
                {
                    andMask[andRow + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                }
                else
                {
                    xor[dst] = b;
                    xor[dst + 1] = g;
                    xor[dst + 2] = r;
                    xor[dst + 3] = a;
                }
                dst += 4;
            }
        }

        using var ms = new MemoryStream(6 + 16 + 40 + xorLen + andLen);
        using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            // ICONDIR
            bw.Write((ushort)0); // reserved
            bw.Write((ushort)1); // type = icon
            bw.Write((ushort)1); // count = 1

            // ICONDIRENTRY
            bw.Write((byte)(w >= 256 ? 0 : w));
            bw.Write((byte)(h >= 256 ? 0 : h));
            bw.Write((byte)0);   // palette
            bw.Write((byte)0);   // reserved
            bw.Write((ushort)1); // planes
            bw.Write((ushort)32);// bpp
            bw.Write((uint)(40 + xorLen + andLen));
            bw.Write((uint)22);  // offset

            // BITMAPINFOHEADER
            bw.Write((uint)40);
            bw.Write(w);
            bw.Write(h * 2);
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)0);
            bw.Write((uint)(xorLen + andLen));
            bw.Write(0);
            bw.Write(0);
            bw.Write((uint)0);
            bw.Write((uint)0);

            bw.Write(xor);
            bw.Write(andMask);
        }

        ms.Position = 0;
        return new Icon(ms);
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
        _taskbarWatcher.Dispose();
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

    /// <summary>
    /// Invisible top-level helper window that receives Windows' TaskbarCreated broadcast
    /// even when the main WPF window has never been shown (e.g. launched minimized at boot).
    /// </summary>
    private sealed class TaskbarCreatedWatcher : Forms.NativeWindow, IDisposable
    {
        private readonly int _taskbarCreatedMsg;
        private readonly Action _onTaskbarCreated;
        private bool _disposed;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string lpString);

        public TaskbarCreatedWatcher(Action onTaskbarCreated)
        {
            _onTaskbarCreated = onTaskbarCreated;
            _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");

            var cp = new Forms.CreateParams
            {
                Caption = "NothingX_TaskbarWatcher",
                Width = 0,
                Height = 0,
                ExStyle = 0x00000080 // WS_EX_TOOLWINDOW (keeps out of Alt+Tab)
            };
            CreateHandle(cp);
        }

        protected override void WndProc(ref Forms.Message m)
        {
            if (!_disposed && _taskbarCreatedMsg != 0 && m.Msg == _taskbarCreatedMsg)
            {
                _onTaskbarCreated();
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
