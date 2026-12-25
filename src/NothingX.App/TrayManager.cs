using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using NothingX.Core.Protocol;
using NothingX.Core.Transport;
using Forms = System.Windows.Forms;

namespace NothingX.App;

/// <summary>
/// Windows System Tray manager using cached status-dot icons (idle / live red / low-battery amber)
/// and a modern frameless Nothing OS–styled WPF flyout instead of a legacy WinForms context menu.
/// </summary>
public sealed class TrayManager : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly TrayPopupWindow _popup;
    private readonly Action _showWindow;
    private readonly Icon _iconIdle;
    private readonly Icon _iconConnected;
    private readonly Icon _iconLowBattery;
    private DateTime _suppressToggleUntil = DateTime.MinValue;

    public TrayManager(NothingDeviceSession session, Action showWindow, Action exitApp, string initialTheme = "dark")
    {
        _showWindow = showWindow;
        _iconIdle = LoadEmbeddedAppIcon();
        _iconConnected = BuildStatusDotIcon(_iconIdle, Color.FromArgb(255, 215, 25, 33));    // Nothing Red = live
        _iconLowBattery = BuildStatusDotIcon(_iconIdle, Color.FromArgb(255, 229, 169, 34));  // Amber = low battery

        _popup = new TrayPopupWindow(session, showWindow, exitApp, initialTheme);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _iconIdle,
            Text = "Nothing X — Disconnected",
            Visible = true
        };

        _notifyIcon.MouseUp += NotifyIcon_MouseUp;
        _notifyIcon.DoubleClick += NotifyIcon_DoubleClick;

        Update(session.State);
    }

    public void Update(DeviceStateSnapshot state)
    {
        UpdateTooltip(state);
        _notifyIcon.Icon = ResolveStatusIcon(state);
        _popup.UpdateState(state);
    }

    public void UpdateTheme(string theme)
    {
        bool light = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);
        _popup.ApplyTheme(light);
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

    private Icon ResolveStatusIcon(DeviceStateSnapshot state)
    {
        if (!state.IsConnected) return _iconIdle;

        bool lowBat = state.Battery.Stereo.Connected
            ? state.Battery.Stereo.Level <= 20
            : (state.Battery.Left.Connected && state.Battery.Left.Level <= 20)
              || (state.Battery.Right.Connected && state.Battery.Right.Level <= 20);

        return lowBat ? _iconLowBattery : _iconConnected;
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

    private static Icon BuildStatusDotIcon(Icon baseIcon, Color dotColor)
    {
        try
        {
            int size = Math.Max(32, Forms.SystemInformation.SmallIconSize.Width);
            using var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawIcon(baseIcon, new Rectangle(0, 0, size, size));

                float dotSize = size * 0.34f;
                float x = size - dotSize - 1f;
                float y = size - dotSize - 1f;

                using var ringBrush = new SolidBrush(Color.FromArgb(240, 12, 12, 15));
                g.FillEllipse(ringBrush, x - 1.5f, y - 1.5f, dotSize + 3f, dotSize + 3f);

                using var dotBrush = new SolidBrush(dotColor);
                g.FillEllipse(dotBrush, x, y, dotSize, dotSize);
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
            return (Icon)baseIcon.Clone();
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.MouseUp -= NotifyIcon_MouseUp;
        _notifyIcon.DoubleClick -= NotifyIcon_DoubleClick;
        _notifyIcon.Dispose();
        _popup.ShutdownClose();
        _iconIdle.Dispose();
        _iconConnected.Dispose();
        _iconLowBattery.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(nint hIcon);
}
