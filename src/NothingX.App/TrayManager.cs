using System.Drawing;
using System.IO;
using System.Reflection;
using NothingX.Core.Protocol;
using NothingX.Core.Transport;
using Forms = System.Windows.Forms;

namespace NothingX.App;

/// <summary>
/// Windows System Tray icon and quick-control menu using the app's embedded icon
/// with live L/C/R battery status and quick controls in the tooltip and context menu.
/// </summary>
public sealed class TrayManager : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly NothingDeviceSession _session;
    private readonly Action _showWindow;
    private readonly Action _exitApp;
    private readonly Icon _appIcon;

    public TrayManager(NothingDeviceSession session, Action showWindow, Action exitApp)
    {
        _session = session;
        _showWindow = showWindow;
        _exitApp = exitApp;
        _appIcon = LoadEmbeddedAppIcon();

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _appIcon,
            Text = "Nothing X — Disconnected",
            ContextMenuStrip = BuildMenu(session.State)
        };
        _notifyIcon.DoubleClick += (_, _) => _showWindow();
        UpdateTooltip(session.State);
        _notifyIcon.Visible = true;
    }

    public void Update(DeviceStateSnapshot state)
    {
        UpdateTooltip(state);
        var oldMenu = _notifyIcon.ContextMenuStrip;
        _notifyIcon.ContextMenuStrip = BuildMenu(state);
        oldMenu?.Dispose();
    }

    private void UpdateTooltip(DeviceStateSnapshot state)
    {
        string tip = state.IsConnected
            ? state.Battery.Stereo.Connected
                ? $"{state.DeviceName}: {state.Battery.Stereo.Level}% | {state.AncMode}"
                : $"{state.DeviceName}\nL:{Fmt(state.Battery.Left)} R:{Fmt(state.Battery.Right)} C:{Fmt(state.Battery.Case)}"
            : "Nothing X — Disconnected";

        // Windows NotifyIcon tooltip limit is 63 chars on older builds (127 on Win10+).
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    private Forms.ContextMenuStrip BuildMenu(DeviceStateSnapshot state)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(state.IsConnected ? $"{state.DeviceName} ({state.ModelCode})" : "Nothing X — Disconnected").Enabled = false;

        if (state.IsConnected)
        {
            string batLine = state.Battery.Stereo.Connected
                ? $"Battery: {state.Battery.Stereo.Level}%{(state.Battery.Stereo.IsCharging ? " ⚡" : "")}"
                : $"L: {Fmt(state.Battery.Left)}  ·  R: {Fmt(state.Battery.Right)}  ·  Case: {Fmt(state.Battery.Case)}";
            menu.Items.Add(batLine).Enabled = false;
            if (!string.IsNullOrEmpty(state.FirmwareVersion))
            {
                menu.Items.Add($"Firmware: v{state.FirmwareVersion}").Enabled = false;
            }
            menu.Items.Add(new Forms.ToolStripSeparator());

            if (state.Profile?.Features.Anc != false)
            {
                var ancMenu = new Forms.ToolStripMenuItem("Noise Control");
                ancMenu.DropDownItems.Add(MakeChecked("Off", state.AncMode == AncMode.Off, () => _ = _session.SetAncAsync(AncMode.Off, state.AncStrength)));
                ancMenu.DropDownItems.Add(MakeChecked("Transparency", state.AncMode == AncMode.Transparency, () => _ = _session.SetAncAsync(AncMode.Transparency, state.AncStrength)));
                ancMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
                ancMenu.DropDownItems.Add(MakeChecked("ANC · High", state.AncMode == AncMode.NoiseCancellation && state.AncStrength == AncStrength.High, () => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.High)));
                ancMenu.DropDownItems.Add(MakeChecked("ANC · Mid", state.AncMode == AncMode.NoiseCancellation && state.AncStrength == AncStrength.Mid, () => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.Mid)));
                ancMenu.DropDownItems.Add(MakeChecked("ANC · Low", state.AncMode == AncMode.NoiseCancellation && state.AncStrength == AncStrength.Low, () => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.Low)));
                ancMenu.DropDownItems.Add(MakeChecked("ANC · Adaptive", state.AncMode == AncMode.NoiseCancellation && state.AncStrength == AncStrength.Adaptive, () => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.Adaptive)));
                menu.Items.Add(ancMenu);
            }

            if (state.Profile?.Presets is { Length: > 0 } presets)
            {
                var eqMenu = new Forms.ToolStripMenuItem("Equalizer");
                foreach (var preset in presets)
                {
                    eqMenu.DropDownItems.Add(MakeChecked(preset.Name, state.EqPresetIndex == preset.Index, () => _ = _session.SetEqPresetAsync(preset.Index)));
                }
                menu.Items.Add(eqMenu);
            }

            menu.Items.Add(MakeChecked("Low Latency Mode", state.LowLatencyMode, () => _ = _session.SetLowLatencyAsync(!state.LowLatencyMode)));
            if (state.Profile?.Features.InEarDetection != false)
            {
                menu.Items.Add(MakeChecked("In-Ear Detection", state.InEarDetection, () => _ = _session.SetInEarDetectionAsync(!state.InEarDetection)));
            }
            if (state.Profile?.Features.SpatialAudio == true)
            {
                menu.Items.Add(MakeChecked("Spatial Audio (Fixed)", state.SpatialAudioMode == SpatialAudioMode.Fixed,
                    () => _ = _session.SetSpatialAudioAsync(state.SpatialAudioMode == SpatialAudioMode.Off ? SpatialAudioMode.Fixed : SpatialAudioMode.Off)));
            }

            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Refresh Status", null, (_, _) => _ = _session.RefreshAllAsync());
        }

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Open Nothing X", null, (_, _) => _showWindow());
        menu.Items.Add("Quit", null, (_, _) => _exitApp());
        return menu;
    }

    private static Forms.ToolStripMenuItem MakeChecked(string label, bool isChecked, Action onClick)
    {
        var item = new Forms.ToolStripMenuItem(label) { Checked = isChecked };
        item.Click += (_, _) => onClick();
        return item;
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
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _appIcon.Dispose();
    }
}
