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
/// Windows System Tray manager using Option J ("Nothing Ring + Live Dot") —
/// a bold, dot-inspired monochrome outer ring that auto-adapts to Windows 11
/// Dark/Light taskbar themes with a crisp centered status dot (red connected,
/// amber low battery ≤20%, subtle muted dot when idle).
/// </summary>
public sealed class TrayManager : IDisposable
{
    private enum RingStatus
    {
        Disconnected,
        Connected,
        Low
    }

    private readonly record struct TrayIconKey(bool LightTaskbar, RingStatus Status);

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
            return new TrayIconKey(_isLightTaskbar, RingStatus.Disconnected);
        }

        bool isLow = (state.Battery.Stereo.Connected && state.Battery.Stereo.Level <= 20)
            || (state.Battery.Left.Connected && state.Battery.Left.Level <= 20)
            || (state.Battery.Right.Connected && state.Battery.Right.Level <= 20);

        return new TrayIconKey(_isLightTaskbar, isLow ? RingStatus.Low : RingStatus.Connected);
    }

    private Icon GetOrCreateIcon(TrayIconKey key)
    {
        if (_iconCache.TryGetValue(key, out Icon? cached))
        {
            return cached;
        }

        Icon icon = BuildRingDotIcon(key);
        _iconCache[key] = icon;
        return icon;
    }

    /// <summary>
    /// Exact vector geometry matching Option J ("Nothing Ring + Live Dot") in a 24×24 viewBox:
    /// bold outer ring (r=8.6, stroke=4.2) + centered disc (r=4.0 live, r=2.2 idle).
    /// </summary>
    private Icon BuildRingDotIcon(TrayIconKey key)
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

                Color baseColor = key.LightTaskbar
                    ? Color.FromArgb(24, 24, 27)
                    : Color.FromArgb(255, 255, 255);
                Color ringColor = key.Status == RingStatus.Disconnected
                    ? Color.FromArgb(key.LightTaskbar ? 174 : 184, baseColor.R, baseColor.G, baseColor.B)
                    : baseColor;
                Color dotColor = key.Status switch
                {
                    RingStatus.Low => Color.FromArgb(245, 165, 36),
                    RingStatus.Connected => Color.FromArgb(255, 36, 46),
                    _ => Color.FromArgb(128, ringColor.R, ringColor.G, ringColor.B)
                };

                float cx = 12f * scale;
                float cy = 12f * scale;
                float ringRadius = 8.6f * scale;
                float strokeWidth = 4.2f * scale;
                using var ringPen = new Pen(ringColor, strokeWidth);
                g.DrawEllipse(ringPen, cx - ringRadius, cy - ringRadius, ringRadius * 2f, ringRadius * 2f);

                float dotRadius = (key.Status == RingStatus.Disconnected ? 2.2f : 4.0f) * scale;
                using var dotBrush = new SolidBrush(dotColor);
                g.FillEllipse(dotBrush, cx - dotRadius, cy - dotRadius, dotRadius * 2f, dotRadius * 2f);
            }

            return CreateDibIconFromBitmap(bmp);
        }
        catch
        {
            return (Icon)_fallbackIcon.Clone();
        }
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
