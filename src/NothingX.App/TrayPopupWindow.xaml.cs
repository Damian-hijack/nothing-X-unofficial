using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NothingX.Core.Protocol;
using NothingX.Core.Transport;
using Forms = System.Windows.Forms;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace NothingX.App;

/// <summary>
/// Frameless, Nothing OS "Glass Bento Stack" (Option 04) WPF flyout anchored near the Windows System Tray.
/// Uses detached translucent floating islands, split battery bar cards, ANC + EQ cycler,
/// native animated sliding toggle switches, and live Obsidian Dark / Chalk Light theme syncing.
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
            SetBrush(res, "IslandBg", 238, 255, 255, 255);      // Frosted chalk glass
            SetBrush(res, "BgElevated", 230, 241, 241, 236);
            SetBrush(res, "BgHover", 231, 231, 223);
            SetBrush(res, "LineSubtle", 207, 207, 199);
            SetBrush(res, "LineStrong", 155, 155, 162);
            SetBrush(res, "TrackFill", 220, 220, 212);
            SetBrush(res, "InkPrimary", 9, 9, 11);
            SetBrush(res, "InkInverse", 255, 255, 255);
            SetBrush(res, "InkMuted", 69, 69, 79);
            SetBrush(res, "AccentRed", 215, 25, 33);
            SetBrush(res, "AccentText", 176, 18, 25);
            SetBrush(res, "AccentSoft", 30, 215, 25, 33);
            SetBrush(res, "WarnAmber", 138, 86, 0);
        }
        else
        {
            SetBrush(res, "IslandBg", 224, 15, 15, 18);         // Smoked obsidian glass
            SetBrush(res, "BgElevated", 210, 24, 24, 29);
            SetBrush(res, "BgHover", 38, 38, 46);
            SetBrush(res, "LineSubtle", 46, 46, 54);
            SetBrush(res, "LineStrong", 69, 69, 79);
            SetBrush(res, "TrackFill", 38, 38, 46);
            SetBrush(res, "InkPrimary", 243, 243, 239);
            SetBrush(res, "InkInverse", 7, 7, 9);
            SetBrush(res, "InkMuted", 154, 154, 164);
            SetBrush(res, "AccentRed", 215, 25, 33);
            SetBrush(res, "AccentText", 255, 82, 89);
            SetBrush(res, "AccentSoft", 42, 215, 25, 33);
            SetBrush(res, "WarnAmber", 229, 169, 34);
        }

        UpdateState(_state);
    }

    public void UpdateState(DeviceStateSnapshot state)
    {
        _state = state;
        bool connected = state.IsConnected;

        HeaderDot.Fill = BrushRes(connected ? "AccentRed" : "LineStrong");
        RefreshBtn.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        RingBtn.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;

        BatteryIslandRow.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        OfflineIsland.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;

        if (!connected)
        {
            HeaderMetaText.Text = "Disconnected";
            OfflineStatusText.Text = string.IsNullOrWhiteSpace(state.ConnectionStatus)
                ? "Pair & connect in Windows Bluetooth"
                : state.ConnectionStatus;
            AncEqIsland.Visibility = Visibility.Collapsed;
            TogglesIsland.Visibility = Visibility.Collapsed;
            return;
        }

        string name = state.Profile?.DisplayName ?? state.DeviceName ?? "Nothing Audio";
        string code = string.IsNullOrEmpty(state.ModelCode) ? "" : $" · {state.ModelCode.ToUpperInvariant()}";
        HeaderMetaText.Text = $"{name}{code}";

        RenderBatteryCards(state.Battery);

        // Island 3: ANC + EQ Cycler
        bool hasAnc = state.Profile?.Features.Anc != false;
        var presets = state.Profile?.Presets;
        bool hasEq = presets is { Length: > 0 };
        AncEqIsland.Visibility = (hasAnc || hasEq) ? Visibility.Visible : Visibility.Collapsed;

        AncSegWrap.Visibility = hasAnc ? Visibility.Visible : Visibility.Collapsed;
        if (hasAnc)
        {
            StyleSegmentBtn(AncOffBtn, state.AncMode == AncMode.Off, isAncRed: false);
            StyleSegmentBtn(AncTranspBtn, state.AncMode == AncMode.Transparency, isAncRed: false);
            StyleSegmentBtn(AncOnBtn, state.AncMode == AncMode.NoiseCancellation, isAncRed: true);

            bool showStrength = state.AncMode == AncMode.NoiseCancellation;
            AncStrengthRow.Visibility = showStrength ? Visibility.Visible : Visibility.Collapsed;
            if (showStrength)
            {
                StyleChipBtn(StrLowBtn, state.AncStrength == AncStrength.Low);
                StyleChipBtn(StrMidBtn, state.AncStrength == AncStrength.Mid);
                StyleChipBtn(StrHighBtn, state.AncStrength == AncStrength.High);
                StyleChipBtn(StrAutoBtn, state.AncStrength == AncStrength.Adaptive);
            }
        }
        else
        {
            AncStrengthRow.Visibility = Visibility.Collapsed;
        }

        EqCycleRow.Visibility = hasEq ? Visibility.Visible : Visibility.Collapsed;
        EqCycleRow.Margin = hasAnc ? new Thickness(3, 9, 1, 1) : new Thickness(3, 2, 1, 2);
        if (hasEq)
        {
            var currentPreset = presets!.FirstOrDefault(p => p.Index == state.EqPresetIndex);
            EqCycleBtn.Content = $"{currentPreset?.Name ?? "Custom"} ▸";
        }

        // Island 4: Sliding Toggle Switch List
        TogglesIsland.Visibility = Visibility.Visible;
        SwitchesStack.Children.Clear();

        AddSwitchRow("Low Latency", "Gaming audio sync", state.LowLatencyMode,
            () => _ = _session.SetLowLatencyAsync(!state.LowLatencyMode), showDivider: false);

        if (state.Profile?.Features.InEarDetection != false)
        {
            AddSwitchRow("In-Ear Detection", "Auto pause / resume", state.InEarDetection,
                () => _ = _session.SetInEarDetectionAsync(!state.InEarDetection), showDivider: true);
        }

        if (state.Profile?.Features.SpatialAudio == true)
        {
            bool spatialOn = state.SpatialAudioMode != SpatialAudioMode.Off;
            AddSwitchRow("Spatial Audio", spatialOn ? "Fixed 3D stage active" : "Stereo playback", spatialOn,
                () => _ = _session.SetSpatialAudioAsync(spatialOn ? SpatialAudioMode.Off : SpatialAudioMode.Fixed), showDivider: true);
        }

        if (state.Profile?.Features.DualConnection == true)
        {
            AddSwitchRow("Dual Connection", "Multipoint PC + phone", state.DualConnectionEnabled,
                () => _ = _session.SetDualConnectionEnabledAsync(!state.DualConnectionEnabled), showDivider: true);
        }

        // Ring footer pill state
        bool isSingleUnit = state.Profile?.FormFactor is FormFactor.OverEar or FormFactor.Neckband;
        bool isRinging = isSingleUnit
            ? state.IsRingingHeadphone
            : (state.IsRingingLeft || state.IsRingingRight);
        RingBtn.Content = isRinging ? "Stop" : "Ring";
        RingBtn.Background = BrushRes(isRinging ? "AccentRed" : "AccentSoft");
        RingBtn.Foreground = isRinging ? WpfBrushes.White : BrushRes("AccentText");
    }

    public void ShowNearCursor()
    {
        UpdateState(_session.State);
        GetCursorPos(out var pt);

        // Measure invisibly first for exact Per-Monitor DPI & ActualHeight with zero flicker.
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
        double h = ActualHeight > 0 ? ActualHeight : 380;

        double targetLeft = cursorX - (w / 2.0);
        double targetTop = workBottom - h + 2;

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

    private void RenderBatteryCards(BatteryState bat)
    {
        BatteryIslandRow.Children.Clear();
        BatteryIslandRow.ColumnDefinitions.Clear();

        if (bat.Stereo.Connected)
        {
            BatteryIslandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var card = BuildBatteryCard("HEADPHONES", bat.Stereo, new Thickness(0));
            Grid.SetColumn(card, 0);
            BatteryIslandRow.Children.Add(card);
            return;
        }

        for (int i = 0; i < 3; i++)
        {
            BatteryIslandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var leftCard = BuildBatteryCard("LEFT", bat.Left, new Thickness(0, 0, 3.5, 0));
        var caseCard = BuildBatteryCard("CASE", bat.Case, new Thickness(2, 0, 2, 0));
        var rightCard = BuildBatteryCard("RIGHT", bat.Right, new Thickness(3.5, 0, 0, 0));

        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(caseCard, 1);
        Grid.SetColumn(rightCard, 2);

        BatteryIslandRow.Children.Add(leftCard);
        BatteryIslandRow.Children.Add(caseCard);
        BatteryIslandRow.Children.Add(rightCard);
    }

    private Border BuildBatteryCard(string label, BatteryUnit unit, Thickness margin)
    {
        double pct = unit.Connected ? Math.Clamp(unit.Level, 0, 100) : 0;
        string fillKey = pct <= 20 ? "AccentRed" : pct <= 40 ? "WarnAmber" : "InkPrimary";

        var stack = new StackPanel();
        var topRow = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
        topRow.Children.Add(new TextBlock
        {
            Text = unit.Connected && unit.IsCharging ? $"{label} ⚡" : label,
            FontFamily = (WpfFontFamily)FindResource("MonoFont"),
            FontSize = 9,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushRes("InkMuted")
        });

        var value = new TextBlock
        {
            Text = unit.Connected ? $"{unit.Level}%" : "—",
            FontFamily = (WpfFontFamily)FindResource("DotFont"),
            FontSize = 16.5,
            FontWeight = FontWeights.Bold,
            Foreground = BrushRes(unit.Connected ? (pct <= 20 ? "AccentText" : "InkPrimary") : "InkMuted"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 6)
        };

        var track = new Border
        {
            Height = 5,
            CornerRadius = new CornerRadius(2.5),
            Background = BrushRes("TrackFill"),
            ClipToBounds = true
        };
        var barGrid = new Grid();
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, pct), GridUnitType.Star) });
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 100 - pct), GridUnitType.Star) });
        if (unit.Connected && pct > 0)
        {
            var fill = new Border
            {
                Background = BrushRes(fillKey)
            };
            BindCapsuleRadius(fill);
            Grid.SetColumn(fill, 0);
            barGrid.Children.Add(fill);
        }
        track.Child = barGrid;

        stack.Children.Add(topRow);
        stack.Children.Add(value);
        stack.Children.Add(track);

        var card = new Border
        {
            Style = (Style)FindResource("IslandBorder"),
            Padding = new Thickness(10, 9.5, 10, 9.5),
            Margin = margin,
            Child = stack
        };
        return card;
    }

    private void AddSwitchRow(string title, string subtitle, bool isOn, Action onClick, bool showDivider)
    {
        if (showDivider)
        {
            SwitchesStack.Children.Add(new Border
            {
                Height = 1,
                Background = BrushRes("LineSubtle"),
                Margin = new Thickness(6, 1, 6, 1)
            });
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = (WpfFontFamily)FindResource("SansFont"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushRes("InkPrimary")
        });
        textStack.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontFamily = (WpfFontFamily)FindResource("SansFont"),
            FontSize = 10,
            Foreground = BrushRes("InkMuted"),
            Margin = new Thickness(0, 0.5, 0, 0)
        });
        grid.Children.Add(textStack);

        // Animated sliding pill switch
        var thumb = new Ellipse
        {
            Width = 13,
            Height = 13,
            Fill = isOn ? WpfBrushes.White : BrushRes("InkMuted"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(isOn ? 17 : 2, 0, 0, 0)
        };
        var switchTrack = new Border
        {
            Width = 34,
            Height = 19,
            CornerRadius = new CornerRadius(9.5),
            Background = BrushRes(isOn ? "AccentRed" : "BgHover"),
            BorderBrush = BrushRes(isOn ? "AccentRed" : "LineStrong"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = thumb
        };
        Grid.SetColumn(switchTrack, 1);
        grid.Children.Add(switchTrack);

        var rowBtn = new WpfButton
        {
            Style = (Style)FindResource("SwitchRowBtn"),
            Content = grid
        };
        rowBtn.Click += (_, _) => onClick();
        SwitchesStack.Children.Add(rowBtn);
    }

    private void StyleSegmentBtn(WpfButton btn, bool active, bool isAncRed)
    {
        if (!active)
        {
            btn.Background = WpfBrushes.Transparent;
            btn.Foreground = BrushRes("InkMuted");
        }
        else if (isAncRed)
        {
            btn.Background = BrushRes("AccentRed");
            btn.Foreground = WpfBrushes.White;
        }
        else
        {
            btn.Background = BrushRes("InkPrimary");
            btn.Foreground = BrushRes("InkInverse");
        }
    }

    private void StyleChipBtn(WpfButton btn, bool active)
    {
        if (!active)
        {
            btn.Background = BrushRes("BgElevated");
            btn.BorderBrush = BrushRes("LineSubtle");
            btn.Foreground = BrushRes("InkMuted");
        }
        else
        {
            btn.Background = BrushRes("AccentSoft");
            btn.BorderBrush = BrushRes("AccentText");
            btn.Foreground = BrushRes("InkPrimary");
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

    private void EqCycleBtn_Click(object sender, RoutedEventArgs e)
    {
        var presets = _state.Profile?.Presets;
        if (presets is not { Length: > 0 }) return;
        int curPos = Array.FindIndex(presets, p => p.Index == _state.EqPresetIndex);
        int nextPos = (curPos + 1) % presets.Length;
        _ = _session.SetEqPresetAsync(presets[nextPos].Index);
    }

    private async void RingBtn_Click(object sender, RoutedEventArgs e)
    {
        bool isSingleUnit = _state.Profile?.FormFactor is FormFactor.OverEar or FormFactor.Neckband;
        if (isSingleUnit)
        {
            await _session.RingAsync("headphone", !_state.IsRingingHeadphone);
            return;
        }
        bool anyRinging = _state.IsRingingLeft || _state.IsRingingRight;
        await _session.RingAsync("left", !anyRinging);
        await _session.RingAsync("right", !anyRinging);
    }

    private static void BindCapsuleRadius(Border border)
    {
        var multi = new MultiBinding { Converter = CapsuleCornerRadiusConverter.Instance };
        multi.Bindings.Add(new System.Windows.Data.Binding(nameof(FrameworkElement.ActualWidth)) { Source = border });
        multi.Bindings.Add(new System.Windows.Data.Binding(nameof(FrameworkElement.ActualHeight)) { Source = border });
        border.SetBinding(Border.CornerRadiusProperty, multi);
    }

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

/// <summary>
/// Computes a CSS-style stadium capsule CornerRadius (min(width, height) / 2).
/// Prevents WPF's Border.CornerRadius="999" distortion where wide pills render as pointed ovals/teardrops.
/// </summary>
public sealed class CapsuleCornerRadiusConverter : IMultiValueConverter
{
    public static readonly CapsuleCornerRadiusConverter Instance = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 2 &&
            values[0] is double w && double.IsFinite(w) &&
            values[1] is double h && double.IsFinite(h) &&
            w > 0 && h > 0)
        {
            return new CornerRadius(Math.Min(w, h) / 2.0);
        }
        return new CornerRadius(0);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
