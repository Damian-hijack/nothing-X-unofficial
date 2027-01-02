using System.IO;
using System.Windows;

namespace NothingX.Setup;

public sealed class SetupOptions
{
    public string PayloadDir { get; init; } = AppContext.BaseDirectory;
    public string Mode { get; init; } = "full"; // "full" | "lite"
    public string Version { get; init; } = "1.3.8";
    public bool IsUninstall { get; init; }
    public bool IsSilent { get; init; }
    public bool IsLite => string.Equals(Mode, "lite", StringComparison.OrdinalIgnoreCase);
}

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var opts = ParseArgs(e.Args);
        if (opts.IsUninstall && opts.IsSilent)
        {
            try
            {
                string installDir = InstallerEngine.ResolveCurrentInstallDirectory();
                InstallerEngine.UninstallSilent(installDir);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to uninstall Nothing X:\n\n{ex.Message}",
                    "Nothing X Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown(1);
            }
            return;
        }

        if (!opts.IsUninstall && opts.IsSilent)
        {
            try
            {
                string targetDir = InstallerEngine.DefaultInstallDir;
                InstallerEngine.Install(
                    opts,
                    targetDir,
                    createDesktopShortcut: false,
                    createStartMenuShortcut: true,
                    launchOnStartup: false,
                    progress: null);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to install Nothing X:\n\n{ex.Message}",
                    "Nothing X Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown(1);
            }
            return;
        }

        var window = new MainWindow(opts);
        MainWindow = window;
        window.Show();
    }

    private static SetupOptions ParseArgs(string[] args)
    {
        string payload = AppContext.BaseDirectory;
        string mode = "full";
        var v = typeof(App).Assembly.GetName().Version;
        string version = v is null ? "1.3.8" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        bool uninstall = false;
        bool silent = false;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
            {
                uninstall = true;
            }
            else if (a.Equals("--silent", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase))
            {
                silent = true;
            }
            else if (a.Equals("--payload", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                payload = args[++i].Trim('"');
            }
            else if (a.Equals("--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                mode = args[++i].Trim('"');
            }
            else if (a.Equals("--version", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                version = args[++i].Trim('"');
            }
        }

        if (!Directory.Exists(payload))
        {
            payload = AppContext.BaseDirectory;
        }

        return new SetupOptions
        {
            PayloadDir = Path.GetFullPath(payload),
            Mode = mode,
            Version = version,
            IsUninstall = uninstall,
            IsSilent = silent
        };
    }
}
