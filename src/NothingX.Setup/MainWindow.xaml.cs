using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace NothingX.Setup;

public partial class MainWindow : Window
{
    private readonly SetupOptions _options;
    private string _installDir;
    private bool _isLight;
    private bool _isBusy;
    private bool _customizeOpen;
    private bool _isUninstallDone;

    public MainWindow(SetupOptions options)
    {
        InitializeComponent();
        _options = options;
        _installDir = options.IsUninstall
            ? InstallerEngine.ResolveCurrentInstallDirectory()
            : InstallerEngine.DefaultInstallDir;

        _isLight = InstallerEngine.IsWindowsLightTheme();
        ApplyTheme(_isLight);

        if (FindResource("DotPulse") is Storyboard pulse)
        {
            pulse.Begin(this, isControllable: true);
        }

        if (_options.IsUninstall)
        {
            HeaderLabel.Text = "UNINSTALL";
            WelcomePanel.Visibility = Visibility.Collapsed;
            UninstallPanel.Visibility = Visibility.Visible;
        }
        else
        {
            string pkgLabel = _options.IsLite ? "Lite (.NET 10)" : "Full Bundle";
            MetaSubtitleText.Text = $"v{_options.Version} · Windows x64 · {pkgLabel}";
            LiteNoticeBorder.Visibility = _options.IsLite ? Visibility.Visible : Visibility.Collapsed;
            UpdatePathLabels();
        }
    }

    private void ApplyTheme(bool light)
    {
        _isLight = light;
        var res = Resources;
        if (light)
        {
            SetBrush(res, "BgBrush", 239, 239, 235);
            SetBrush(res, "DotColorBrush", 23, 14, 14, 16);
            SetBrush(res, "SurfaceBrush", 255, 255, 255);
            SetBrush(res, "ElevBrush", 243, 243, 238);
            SetBrush(res, "HoverBrush", 231, 231, 223);
            SetBrush(res, "BorderBrushTheme", 207, 207, 200);
            SetBrush(res, "BorderStrongBrush", 155, 155, 162);
            SetBrush(res, "TextBrush", 9, 9, 11);
            SetBrush(res, "MutedBrush", 75, 75, 84);
            SetBrush(res, "SubtleBrush", 102, 102, 112);
            SetBrush(res, "AccentBrush", 215, 25, 33);
            SetBrush(res, "AccentTextBrush", 176, 18, 25);
            SetBrush(res, "WarnBrush", 154, 96, 0);
            SetBrush(res, "WarnBgBrush", 42, 229, 169, 34);
            SetBrush(res, "WarnBorderBrush", 90, 229, 169, 34);
            SetBrush(res, "InvBgBrush", 9, 9, 11);
            SetBrush(res, "InvFgBrush", 243, 243, 239);
            SetBrush(res, "OkBrush", 22, 163, 74);
            SetBrush(res, "OkBgBrush", 32, 34, 197, 94);
        }
        else
        {
            SetBrush(res, "BgBrush", 5, 5, 6);
            SetBrush(res, "DotColorBrush", 18, 255, 255, 255);
            SetBrush(res, "SurfaceBrush", 15, 15, 18);
            SetBrush(res, "ElevBrush", 22, 22, 26);
            SetBrush(res, "HoverBrush", 30, 30, 35);
            SetBrush(res, "BorderBrushTheme", 38, 38, 43);
            SetBrush(res, "BorderStrongBrush", 60, 60, 68);
            SetBrush(res, "TextBrush", 243, 243, 239);
            SetBrush(res, "MutedBrush", 139, 139, 147);
            SetBrush(res, "SubtleBrush", 95, 95, 103);
            SetBrush(res, "AccentBrush", 215, 25, 33);
            SetBrush(res, "AccentTextBrush", 255, 75, 82);
            SetBrush(res, "WarnBrush", 229, 169, 34);
            SetBrush(res, "WarnBgBrush", 36, 229, 169, 34);
            SetBrush(res, "WarnBorderBrush", 85, 229, 169, 34);
            SetBrush(res, "InvBgBrush", 243, 243, 239);
            SetBrush(res, "InvFgBrush", 5, 5, 6);
            SetBrush(res, "OkBrush", 34, 197, 94);
            SetBrush(res, "OkBgBrush", 36, 34, 197, 94);
        }
    }

    private static void SetBrush(ResourceDictionary res, string key, byte r, byte g, byte b)
        => res[key] = new SolidColorBrush(Color.FromRgb(r, g, b));

    private static void SetBrush(ResourceDictionary res, string key, byte a, byte r, byte g, byte b)
        => res[key] = new SolidColorBrush(Color.FromArgb(a, r, g, b));

    private void UpdatePathLabels()
    {
        string display = _installDir;
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData) &&
            display.StartsWith(localAppData, StringComparison.OrdinalIgnoreCase))
        {
            display = "%LocalAppData%" + display[localAppData.Length..];
        }

        InstallPathText.Text = display;
        FooterHintText.Text = $"Installs to {display}";
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is not System.Windows.Controls.Button)
        {
            try { DragMove(); } catch { }
        }
    }

    private void ThemeBtn_Click(object sender, RoutedEventArgs e) => ApplyTheme(!_isLight);

    private void MinimizeBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        Close();
    }

    private void CustomizeBtn_Click(object sender, RoutedEventArgs e)
    {
        _customizeOpen = !_customizeOpen;
        CustomizeDrawer.Visibility = _customizeOpen ? Visibility.Visible : Visibility.Collapsed;
        FooterHintText.Visibility = _customizeOpen ? Visibility.Collapsed : Visibility.Visible;
        CustomizeBtnText.Text = _customizeOpen ? "Hide options" : "Customize install";
        if (CustomizeChevron.RenderTransform is RotateTransform rt)
        {
            rt.Angle = _customizeOpen ? 180 : 0;
        }
    }

    private void BrowseBtn_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose Nothing X install folder",
            InitialDirectory = Directory.Exists(_installDir)
                ? _installDir
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            string picked = dialog.FolderName.Trim();
            if (!picked.EndsWith("NothingX", StringComparison.OrdinalIgnoreCase))
            {
                picked = Path.Combine(picked, "NothingX");
            }
            _installDir = picked;
            UpdatePathLabels();
        }
    }

    private async void InstallBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        _isBusy = true;

        bool desktop = ChkDesktop.IsChecked == true;
        bool startMenu = ChkStartMenu.IsChecked == true;
        bool startup = ChkStartup.IsChecked == true;
        string targetDir = _installDir;

        WelcomePanel.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressTitleText.Text = "Installing…";
        SetProgress(4, "Starting setup…");

        var progress = new Progress<InstallProgress>(p => SetProgress(p.Percent, p.Status));

        try
        {
            await Task.Run(() => InstallerEngine.Install(_options, targetDir, desktop, startMenu, startup, progress));

            SetProgress(100, "Done!");
            await Task.Delay(250);

            SwitchLogoToComplete();
            DoneBadgeText.Text = $"INSTALLED · v{_options.Version}";
            DoneHeadingText.Text = "Ready to listen.";
            DoneBodyText.Text = "Nothing X is installed in your user folder and ready to auto-detect your earbuds.";
            DonePrimaryBtn.Content = "Open Nothing X";
            DoneSecondaryBtn.Visibility = Visibility.Visible;
            _isUninstallDone = false;

            ProgressPanel.Visibility = Visibility.Collapsed;
            DonePanel.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Nothing X could not finish installing:\n\n{ex.Message}",
                "Nothing X Setup",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ProgressPanel.Visibility = Visibility.Collapsed;
            WelcomePanel.Visibility = Visibility.Visible;
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async void ConfirmUninstallBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        _isBusy = true;

        string targetDir = _installDir;
        UninstallPanel.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressTitleText.Text = "Uninstalling…";
        SetProgress(5, "Starting uninstall…");

        var progress = new Progress<InstallProgress>(p => SetProgress(p.Percent, p.Status));

        try
        {
            await Task.Run(() => InstallerEngine.Uninstall(targetDir, progress));
            SetProgress(100, "Done!");
            await Task.Delay(220);

            SwitchLogoToComplete();
            DoneBadgeText.Text = "REMOVED";
            DoneHeadingText.Text = "Uninstalled.";
            DoneBodyText.Text = "Nothing X was removed cleanly. Your saved settings in %LocalAppData%\\NothingX were kept.";
            DonePrimaryBtn.Content = "Close";
            DoneSecondaryBtn.Visibility = Visibility.Collapsed;
            _isUninstallDone = true;

            ProgressPanel.Visibility = Visibility.Collapsed;
            DonePanel.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Nothing X could not finish uninstalling:\n\n{ex.Message}",
                "Nothing X Uninstall",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ProgressPanel.Visibility = Visibility.Collapsed;
            UninstallPanel.Visibility = Visibility.Visible;
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void DonePrimaryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_isUninstallDone)
        {
            try
            {
                InstallerEngine.LaunchInstalledApp(_installDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Installed successfully, but could not launch Nothing X:\n\n{ex.Message}",
                    "Nothing X Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        Close();
    }

    private void SwitchLogoToComplete()
    {
        if (FindResource("DotPulse") is Storyboard pulse)
        {
            pulse.Stop(this);
        }
        LogoCenterDot.Opacity = 1.0;
        LogoCenterDot.Fill = (Brush)Resources["OkBrush"];
    }

    private void SetProgress(int percent, string status)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        ProgressStatusText.Text = status;
        ProgressPercentText.Text = $"{clamped}%";

        double trackWidth = ProgressFill.Parent is FrameworkElement fe && fe.ActualWidth > 4
            ? fe.ActualWidth - 2
            : 352;
        double targetW = Math.Max(0, trackWidth * (clamped / 100.0));
        ProgressFill.BeginAnimation(WidthProperty, new DoubleAnimation(targetW, TimeSpan.FromMilliseconds(180)));
    }
}
