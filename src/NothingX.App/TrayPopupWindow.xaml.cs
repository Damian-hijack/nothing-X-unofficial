using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NothingX.Core.Protocol;
using NothingX.Core.Transport;
using Forms = System.Windows.Forms;
using WpfBrush = System.Windows.Media.Brush;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfPath = System.Windows.Shapes.Path;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace NothingX.App;

/// <summary>
/// Frameless, Nothing OS–styled WPF flyout anchored near the Windows System Tray icon.
/// Supports live Obsidian Dark / Chalk Light theme syncing, dot-matrix typography,
/// circular battery arc gauges, ANC controls, EQ presets, quick toggles, and Find/Ring.
/// </summary>
public partial class TrayPopupWindow : Window
{
    private readonly NothingDeviceSession _session;
    private readonly Action _showWindow;
    private readonly Action _exitApp;
    private DeviceStateSnapshot _state;
    private bool _allowClose;
    private bool _isLight;

    public DateTime LastHiddenUtc { get; private set; } = DateTime.MinValue;

    public TrayPopupWindow(NothingDeviceSession session, Action showWindow, Action exitApp, string initialTheme = "dark")
    {
        InitializeComponent();
        _session = session;
        _showWindow = showWindow;
        _exitApp = exitApp;
        _state = session.State;

        ApplyTheme(string.Equals(initialTheme, "light", StringComparison.OrdinalIgnoreCase));
        UpdateState(_state);

        Deactivated += (_, _) => HidePopup();
        PreviewKeyDown += TrayPopupWindow_PreviewKeyDown;
    }

    public void ApplyTheme(bool light)
    {
        _isLight = light;
        var res = Resources;
        if (light)
        {
            SetBrush(res, "BgSurface", 255, 255, 255);
            SetBrush(res, "BgElevated", 243, 243, 238);
            SetBrush(res, "BgHover", 231, 231, 223);
            SetBrush(res, "LineSubtle", 207, 207, 200);
            SetBrush(res, "LineStrong", 155, 155, 162);
            SetBrush(res, "InkPrimary", 9, 9, 11);
            SetBrush(res, "InkInverse", 255, 255, 255);
            SetBrush(res, "InkMuted", 65, 65, 73);
            SetBrush(res, "AccentRed", 215, 25, 33);
            SetBrush(res, "AccentText", 176, 18, 25);
            SetBrush(res, "AccentSoft", 28, 215, 25, 33);
            SetBrush(res, "WarnAmber", 138, 86, 0);
            SetBrush(res, "DotGridColor", 20, 14, 14, 16);
        }
        else
        {
            SetBrush(res, "BgSurface", 15, 15, 18);
            SetBrush(res, "BgElevated", 22, 22, 26);
            SetBrush(res, "BgHover", 30, 30, 35);
            SetBrush(res, "LineSubtle", 38, 38, 43);
            SetBrush(res, "LineStrong", 60, 60, 68);
            SetBrush(res, "InkPrimary", 243, 243, 239);
            SetBrush(res, "InkInverse", 5, 5, 6);
            SetBrush(res, "InkMuted", 139, 139, 147);
            SetBrush(res, "AccentRed", 215, 25, 33);
            SetBrush(res, "AccentText", 255, 75, 82);
            SetBrush(res, "AccentSoft", 36, 215, 25, 33);
            SetBrush(res, "WarnAmber", 229, 169, 34);
            SetBrush(res, "DotGridColor", 16, 255, 255, 255);
        }

        // Re-render dynamic buttons & gauges using refreshed brushes.
        if (ShellBorder.Effect is System.Windows.Media.Effects.DropShadowEffect fx)
        {
            fx.Opacity = light ? 0.22 : 0.48;
        }
        UpdateState(_state);
    }

    public void UpdateState(DeviceStateSnapshot state)
    {
        _state = state;
        bool connected = state.IsConnected;

        HeaderDot.Fill = BrushRes(connected ? "AccentRed" : "LineStrong");
        HeaderBadge.Text = connected ? "LIVE" : "OFFLINE";
        HeaderBadge.Foreground = BrushRes(connected ? "AccentText" : "InkMuted");
        RefreshBtn.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;

        ConnectedCard.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        DisconnectedCard.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;

        if (!connected)
        {
            OfflineStatusText.Text = string.IsNullOrWhiteSpace(state.ConnectionStatus)
                ? "Pair & connect in Windows Bluetooth"
                : state.ConnectionStatus;
            AncSection.Visibility = Visibility.Collapsed;
            EqSection.Visibility = Visibility.Collapsed;
            QuickControlsSection.Visibility = Visibility.Collapsed;
            return;
        }

        DeviceNameText.Text = (state.Profile?.DisplayName ?? state.DeviceName ?? "Nothing Audio").ToUpperInvariant();
        string fw = string.IsNullOrEmpty(state.FirmwareVersion) ? "FW —" : $"FW v{state.FirmwareVersion}";
        DeviceMetaText.Text = $"{fw} · {(state.Profile?.Brand == DeviceBrand.Cmf ? "CMF BY NOTHING" : "NOTHING AUDIO")}";
        ModelChipText.Text = string.IsNullOrEmpty(state.ModelCode) ? "AUTO" : state.ModelCode.ToUpperInvariant();

        RenderBatteryRings(state.Battery);

        // Noise control
        bool hasAnc = state.Profile?.Features.Anc != false;
        AncSection.Visibility = hasAnc ? Visibility.Visible : Visibility.Collapsed;
        if (hasAnc)
        {
            AncReadoutText.Text = state.AncMode == AncMode.NoiseCancellation
                ? $"ANC · {state.AncStrength.ToString().ToUpperInvariant()}"
                : state.AncMode == AncMode.Transparency ? "TRANSPARENCY" : "OFF";
            AncReadoutText.Foreground = BrushRes(state.AncMode == AncMode.NoiseCancellation ? "AccentText" : "InkMuted");

            StyleSegmentBtn(AncOffBtn, state.AncMode == AncMode.Off, isAncRed: false);
            StyleSegmentBtn(AncTranspBtn, state.AncMode == AncMode.Transparency, isAncRed: false);
            StyleSegmentBtn(AncOnBtn, state.AncMode == AncMode.NoiseCancellation, isAncRed: true);

            bool showStrength = state.AncMode == AncMode.NoiseCancellation;
            AncStrengthRow.Visibility = showStrength ? Visibility.Visible : Visibility.Collapsed;
            if (showStrength)
            {
                StyleChipBtn(StrLowBtn, state.AncStrength == AncStrength.Low, redSoft: true);
                StyleChipBtn(StrMidBtn, state.AncStrength == AncStrength.Mid, redSoft: true);
                StyleChipBtn(StrHighBtn, state.AncStrength == AncStrength.High, redSoft: true);
                StyleChipBtn(StrAutoBtn, state.AncStrength == AncStrength.Adaptive, redSoft: true);
            }
        }

        // EQ presets
        var presets = state.Profile?.Presets;
        EqSection.Visibility = presets is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        if (presets is { Length: > 0 })
        {
            var activePreset = presets.FirstOrDefault(p => p.Index == state.EqPresetIndex);
            EqReadoutText.Text = (activePreset?.Name ?? "CUSTOM").ToUpperInvariant();
            EqPresetWrap.Children.Clear();
            foreach (var preset in presets)
            {
                bool active = state.EqPresetIndex == preset.Index;
                var btn = new WpfButton
                {
                    Content = preset.Name.ToUpperInvariant(),
                    Style = (Style)FindResource("PillBtn"),
                    Padding = new Thickness(9, 4.5, 9, 4.5),
                    FontSize = 8.5,
                    Margin = new Thickness(0, 0, 4, 4)
                };
                StyleChipBtn(btn, active, redSoft: false);
                int idx = preset.Index;
                btn.Click += (_, _) => _ = _session.SetEqPresetAsync(idx);
                EqPresetWrap.Children.Add(btn);
            }
        }

        // Quick controls
        QuickControlsSection.Visibility = Visibility.Visible;
        QuickTogglesGrid.Children.Clear();

        AddQuickToggle("LOW LATENCY", state.LowLatencyMode, () => _ = _session.SetLowLatencyAsync(!state.LowLatencyMode));
        if (state.Profile?.Features.InEarDetection != false)
        {
            AddQuickToggle("IN-EAR DETECT", state.InEarDetection, () => _ = _session.SetInEarDetectionAsync(!state.InEarDetection));
        }
        if (state.Profile?.Features.SpatialAudio == true)
        {
            bool spatialOn = state.SpatialAudioMode != SpatialAudioMode.Off;
            AddQuickToggle(spatialOn ? "SPATIAL · ON" : "SPATIAL AUDIO", spatialOn,
                () => _ = _session.SetSpatialAudioAsync(spatialOn ? SpatialAudioMode.Off : SpatialAudioMode.Fixed));
        }
        if (state.Profile?.Features.DualConnection == true)
        {
            AddQuickToggle("DUAL CONNECT", state.DualConnectionEnabled,
                () => _ = _session.SetDualConnectionEnabledAsync(!state.DualConnectionEnabled));
        }

        // Ring row
        RingRow.Children.Clear();
        bool isSingleUnit = state.Profile?.FormFactor is FormFactor.OverEar or FormFactor.Neckband;
        RingRow.Columns = isSingleUnit ? 1 : 2;
        if (isSingleUnit)
        {
            AddRingButton(state.IsRingingHeadphone ? "STOP RING" : "RING HEADPHONES", state.IsRingingHeadphone,
                () => _ = _session.RingAsync("headphone", !state.IsRingingHeadphone));
        }
        else
        {
            AddRingButton(state.IsRingingLeft ? "STOP L" : "RING L", state.IsRingingLeft,
                () => _ = _session.RingAsync("left", !state.IsRingingLeft), new Thickness(0, 0, 2.5, 0));
            AddRingButton(state.IsRingingRight ? "STOP R" : "RING R", state.IsRingingRight,
                () => _ = _session.RingAsync("right", !state.IsRingingRight), new Thickness(2.5, 0, 0, 0));
        }
    }

    public void ShowNearCursor()
    {
        UpdateState(_session.State);
        GetCursorPos(out var pt);

        // Render off-screen invisibly first to compute exact Per-Monitor DPI & ActualHeight with zero jump.
        Opacity = 0;
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        var source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y));
        var work = screen.WorkingArea;
        double workLeft = work.Left / scaleX;
        double workTop = work.Top / scaleY;
        double workRight = work.Right / scaleX;
        double workBottom = work.Bottom / scaleY;

        double cursorX = pt.X / scaleX;
        double cursorY = pt.Y / scaleY;
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : 360;

        double targetLeft = cursorX - (w / 2.0);
        double targetTop = workBottom - h + 2; // Compensates for 10px outer shadow margin

        // If cursor is in the upper half (top taskbar), anchor below top edge instead.
        if (cursorY < workTop + 120)
        {
            targetTop = workTop - 2;
        }

        targetLeft = Math.Clamp(targetLeft, workLeft + 2, Math.Max(workLeft + 2, workRight - w - 2));
        targetTop = Math.Clamp(targetTop, workTop - 2, Math.Max(workTop - 2, workBottom - h + 2));

        Left = targetLeft;
        Top = targetTop;
        Activate();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
        SlideTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
    }

    public void HidePopup()
    {
        if (!IsVisible) return;
        LastHiddenUtc = DateTime.UtcNow;
        BeginAnimation(OpacityProperty, null);
        Hide();
    }

    public void ShutdownClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HidePopup();
            return;
        }
        base.OnClosing(e);
    }

    private void TrayPopupWindow_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HidePopup();
            e.Handled = true;
        }
    }

    private void RenderBatteryRings(BatteryState bat)
    {
        BatteryRingsGrid.Children.Clear();
        if (bat.Stereo.Connected)
        {
            BatteryRingsGrid.Columns = 1;
            BatteryRingsGrid.Children.Add(BuildBatteryRing("HEADPHONES", bat.Stereo));
        }
        else
        {
            BatteryRingsGrid.Columns = 3;
            BatteryRingsGrid.Children.Add(BuildBatteryRing("LEFT", bat.Left));
            BatteryRingsGrid.Children.Add(BuildBatteryRing("CASE", bat.Case));
            BatteryRingsGrid.Children.Add(BuildBatteryRing("RIGHT", bat.Right));
        }
    }

    private UIElement BuildBatteryRing(string label, BatteryUnit unit)
    {
        double pct = unit.Connected ? Math.Clamp(unit.Level, 0, 100) : 0;
        const double size = 50;
        const double stroke = 4.2;
        const double center = size / 2.0;
        const double radius = (size - stroke) / 2.0;

        var host = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        var grid = new Grid { Width = size, Height = size };

        var track = new Ellipse
        {
            Width = size - stroke,
            Height = size - stroke,
            Stroke = _isLight ? new SolidColorBrush(WpfColor.FromRgb(220, 220, 212)) : BrushRes("LineSubtle"),
            StrokeThickness = stroke
        };
        grid.Children.Add(track);

        if (unit.Connected && pct > 0)
        {
            string strokeKey = pct <= 20 ? "AccentRed" : pct <= 40 ? "WarnAmber" : "InkPrimary";
            var arc = new WpfPath
            {
                Stroke = BrushRes(strokeKey),
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = BuildArcGeometry(pct, radius, center, center)
            };
            grid.Children.Add(arc);
        }

        string valText = unit.Connected ? $"{unit.Level}%" : "—";
        var text = new TextBlock
        {
            Text = valText,
            FontFamily = (WpfFontFamily)FindResource("DotFont"),
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = BrushRes(unit.Connected ? "InkPrimary" : "InkMuted"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        grid.Children.Add(text);

        if (unit.Connected && unit.IsCharging)
        {
            var chargeDot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = BrushRes("AccentRed"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 1, 0),
                ToolTip = "Charging"
            };
            grid.Children.Add(chargeDot);
        }

        var caption = new TextBlock
        {
            Text = unit.Connected && unit.IsCharging ? $"{label} ⚡" : label,
            FontFamily = (WpfFontFamily)FindResource("MonoFont"),
            FontSize = 8.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushRes("InkMuted"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };

        host.Children.Add(grid);
        host.Children.Add(caption);
        return host;
    }

    private static Geometry BuildArcGeometry(double percent, double radius, double cx, double cy)
    {
        double clamped = Math.Clamp(percent, 0.5, 99.95);
        double angleDeg = clamped * 3.6;
        double startRad = -Math.PI / 2.0;
        double endRad = startRad + (angleDeg * Math.PI / 180.0);

        var start = new WpfPoint(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
        var end = new WpfPoint(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

        var fig = new PathFigure { StartPoint = start, IsClosed = false };
        fig.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new WpfSize(radius, radius),
            IsLargeArc = angleDeg > 180.0,
            SweepDirection = SweepDirection.Clockwise
        });
        return new PathGeometry([fig]);
    }

    private void AddQuickToggle(string label, bool isOn, Action onClick)
    {
        int idx = QuickTogglesGrid.Children.Count;
        var margin = (idx % 2 == 0) ? new Thickness(0, 0, 2.5, 5) : new Thickness(2.5, 0, 0, 5);

        var content = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.Children.Add(new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = BrushRes(isOn ? "AccentRed" : "LineStrong"),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        content.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = (WpfFontFamily)FindResource("MonoFont"),
            FontSize = 8.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushRes(isOn ? "InkPrimary" : "InkMuted"),
            VerticalAlignment = VerticalAlignment.Center
        });

        var btn = new WpfButton
        {
            Content = content,
            Style = (Style)FindResource("PillBtn"),
            Margin = margin,
            Padding = new Thickness(8, 6.5, 8, 6.5),
            Background = BrushRes(isOn ? "AccentSoft" : "BgElevated"),
            BorderBrush = BrushRes(isOn ? "AccentText" : "LineSubtle")
        };
        btn.Click += (_, _) => onClick();
        QuickTogglesGrid.Children.Add(btn);
    }

    private void AddRingButton(string label, bool ringing, Action onClick, Thickness? margin = null)
    {
        var btn = new WpfButton
        {
            Content = label,
            Style = (Style)FindResource("PillBtn"),
            Margin = margin ?? new Thickness(0),
            Padding = new Thickness(8, 6, 8, 6),
            FontSize = 8.5,
            Background = BrushRes(ringing ? "AccentRed" : "AccentSoft"),
            BorderBrush = BrushRes(ringing ? "AccentRed" : "AccentText"),
            Foreground = ringing ? System.Windows.Media.Brushes.White : BrushRes("AccentText")
        };
        btn.Click += (_, _) => onClick();
        RingRow.Children.Add(btn);
    }

    private void StyleSegmentBtn(WpfButton btn, bool active, bool isAncRed)
    {
        if (!active)
        {
            btn.Background = System.Windows.Media.Brushes.Transparent;
            btn.Foreground = BrushRes("InkMuted");
        }
        else if (isAncRed)
        {
            btn.Background = BrushRes("AccentRed");
            btn.Foreground = System.Windows.Media.Brushes.White;
        }
        else
        {
            btn.Background = BrushRes("InkPrimary");
            btn.Foreground = BrushRes("InkInverse");
        }
    }

    private void StyleChipBtn(WpfButton btn, bool active, bool redSoft)
    {
        if (!active)
        {
            btn.Background = BrushRes("BgElevated");
            btn.BorderBrush = BrushRes("LineSubtle");
            btn.Foreground = BrushRes("InkMuted");
        }
        else if (redSoft)
        {
            btn.Background = BrushRes("AccentSoft");
            btn.BorderBrush = BrushRes("AccentText");
            btn.Foreground = BrushRes("InkPrimary");
        }
        else
        {
            btn.Background = BrushRes("InkPrimary");
            btn.BorderBrush = BrushRes("InkPrimary");
            btn.Foreground = BrushRes("InkInverse");
        }
    }

    private WpfBrush BrushRes(string key) => (WpfBrush)Resources[key];

    private static void SetBrush(ResourceDictionary res, string key, byte r, byte g, byte b)
        => res[key] = new SolidColorBrush(WpfColor.FromRgb(r, g, b));

    private static void SetBrush(ResourceDictionary res, string key, byte a, byte r, byte g, byte b)
        => res[key] = new SolidColorBrush(WpfColor.FromArgb(a, r, g, b));

    private void RefreshBtn_Click(object sender, RoutedEventArgs e) => _ = _session.RefreshAllAsync();
    private void AncOffBtn_Click(object sender, RoutedEventArgs e) => _ = _session.SetAncAsync(AncMode.Off, _state.AncStrength);
    private void AncTranspBtn_Click(object sender, RoutedEventArgs e) => _ = _session.SetAncAsync(AncMode.Transparency, _state.AncStrength);
    private void AncOnBtn_Click(object sender, RoutedEventArgs e) => _ = _session.SetAncAsync(AncMode.NoiseCancellation, _state.AncStrength);
    private void StrLowBtn_Click(object sender, RoutedEventArgs e) => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.Low);
    private void StrMidBtn_Click(object sender, RoutedEventArgs e) => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.Mid);
    private void StrHighBtn_Click(object sender, RoutedEventArgs e) => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.High);
    private void StrAutoBtn_Click(object sender, RoutedEventArgs e) => _ = _session.SetAncAsync(AncMode.NoiseCancellation, AncStrength.Adaptive);

    private void OpenBtn_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
        _showWindow();
    }

    private void QuitBtn_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
        _exitApp();
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }
}
