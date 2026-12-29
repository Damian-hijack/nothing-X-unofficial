using System.IO;
using System.Threading;
using System.Windows.Threading;
using NothingX.Core.Devices;
using NothingX.Core.Settings;
using WpfApp = System.Windows.Application;

namespace NothingX.App;

public partial class App : WpfApp
{
    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private MainWindow? _mainWindow;
    private string _logPath = Path.Combine(GetExecutableDirectory(), "data", "startup.log");

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        RegisterGlobalExceptionHandlers();

        try
        {
            _singleInstanceMutex = new Mutex(true, @"Local\NothingXForWindows_SingleInstance", out bool isFirstInstance);
            _ownsMutex = isFirstInstance;
            if (!isFirstInstance)
            {
                Shutdown();
                return;
            }

            string exeDir = GetExecutableDirectory();
            bool forceInstalled = e.Args.Any(a => a.Equals("--installed", StringComparison.OrdinalIgnoreCase))
                || File.Exists(Path.Combine(exeDir, "installed.mode"));
            bool forcePortable = e.Args.Any(a => a.Equals("--portable", StringComparison.OrdinalIgnoreCase))
                || File.Exists(Path.Combine(exeDir, "portable.mode"));
            bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
            bool forceDemo = e.Args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));

            // Portable by default unless installed under Program Files / %LocalAppData%\Programs\NothingX or flagged with installed.mode / --installed.
            bool portableMode = forcePortable || (!forceInstalled && !IsUnderInstallDirectory(exeDir));
            string dataDir = ResolveWritableDataDirectory(exeDir, portableMode, out portableMode);
            _logPath = Path.Combine(dataDir, "startup.log");

            var settings = AppSettings.Load(dataDir);
            settings.SimulatorMode = forceDemo;
            settings.AutoConnect = true;
            if (!forceDemo)
            {
                try { settings.Save(dataDir); } catch { }
            }

            string customProfilesDir = Path.Combine(dataDir, "profiles");
            try
            {
                DeviceCatalog.LoadCustomProfilesFromDirectory(customProfilesDir);
            }
            catch (Exception ex)
            {
                LogError("CustomProfilesLoad", ex);
            }

            if (settings.LaunchOnStartup)
            {
                try
                {
                    StartupManager.SyncEnabledPath(installedMode: !portableMode);
                }
                catch (Exception ex)
                {
                    LogError("StartupSync", ex);
                }
            }

            _mainWindow = new MainWindow(settings, dataDir, portableMode, LogError);
            MainWindow = _mainWindow;
            if (!startMinimized && !settings.StartMinimizedToTray)
            {
                _mainWindow.Show();
                _mainWindow.Activate();
            }
        }
        catch (Exception ex)
        {
            LogError("OnStartup", ex);
            ShowError($"Nothing X failed to start.\n\n{ex.Message}\n\nDetails were written to:\n{_logPath}");
            Shutdown(1);
        }
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            LogError("DispatcherUnhandledException", args.Exception);
            ShowError($"Unexpected UI error:\n\n{args.Exception.Message}\n\nLog: {_logPath}");
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                LogError("AppDomain.UnhandledException", ex);
                ShowError($"Fatal error:\n\n{ex.Message}\n\nLog: {_logPath}");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogError("UnobservedTaskException", args.Exception);
            args.SetObserved();
        };
    }

    private void LogError(string context, Exception ex)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_logPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.AppendAllText(
                _logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Never throw while logging an error.
        }
    }

    private static void ShowError(string message)
    {
        try
        {
            System.Windows.MessageBox.Show(
                message,
                "Nothing X for Windows",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
        catch
        {
            // Ignore UI dialog failures during shutdown.
        }
    }

    private static string GetExecutableDirectory()
    {
        string? processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            string? dir = Path.GetDirectoryName(processPath);
            if (!string.IsNullOrWhiteSpace(dir)) return dir;
        }
        return AppContext.BaseDirectory;
    }

    private static bool IsUnderInstallDirectory(string path)
    {
        string full = Path.GetFullPath(path);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string perUserPrograms = string.IsNullOrEmpty(localAppData)
            ? ""
            : Path.Combine(localAppData, "Programs", "NothingX");

        return (!string.IsNullOrEmpty(pf) && full.StartsWith(pf, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrEmpty(pf86) && full.StartsWith(pf86, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrEmpty(perUserPrograms) && full.StartsWith(perUserPrograms, StringComparison.OrdinalIgnoreCase));
    }

    private static string ResolveWritableDataDirectory(string exeDir, bool preferPortable, out bool actualPortable)
    {
        if (preferPortable)
        {
            string candidate = Path.Combine(exeDir, "data");
            try
            {
                Directory.CreateDirectory(candidate);
                string probe = Path.Combine(candidate, ".write-probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                actualPortable = true;
                return candidate;
            }
            catch
            {
                // Read-only USB/folder fallback without crashing
            }
        }

        actualPortable = false;
        string fallback = AppSettings.GetDefaultDataDirectory(portableMode: false);
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        _mainWindow?.ForceClose();
        if (_ownsMutex && _singleInstanceMutex is not null)
        {
            try
            {
                _singleInstanceMutex.ReleaseMutex();
            }
            catch
            {
                // Ignore if released from a different thread or already abandoned.
            }
        }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
