using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace NothingX.Setup;

public sealed record InstallProgress(int Percent, string Status);

public static class InstallerEngine
{
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NothingX";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string RunValueName = "NothingXForWindows";
    private const string AppDisplayName = "Nothing X";
    private const string AppPublisher = "Nothing X Community (Unofficial)";

    public static string DefaultInstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "NothingX");

    public static string UserDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NothingX");

    public static string ResolveCurrentInstallDirectory()
    {
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = hive.OpenSubKey(UninstallKeyPath, writable: false);
            if (key?.GetValue("InstallLocation") is string loc && !string.IsNullOrWhiteSpace(loc))
            {
                return Path.GetFullPath(loc);
            }
        }
        catch
        {
            // Fall back to executing directory.
        }

        string? exe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exe))
        {
            string? dir = Path.GetDirectoryName(exe);
            if (!string.IsNullOrWhiteSpace(dir)) return dir;
        }
        return DefaultInstallDir;
    }

    public static void Install(
        SetupOptions options,
        string installDir,
        bool createDesktopShortcut,
        bool createStartMenuShortcut,
        bool launchOnStartup,
        IProgress<InstallProgress>? progress)
    {
        installDir = Path.GetFullPath(installDir.Trim());
        string payloadDir = Path.GetFullPath(options.PayloadDir);
        string appExePath = Path.Combine(installDir, "NothingX.exe");
        string uninstallerExePath = Path.Combine(installDir, "NothingX.Setup.exe");

        progress?.Report(new InstallProgress(6, "Closing running Nothing X instance…"));
        StopRunningApp();

        progress?.Report(new InstallProgress(14, "Preparing install folder…"));
        Directory.CreateDirectory(installDir);

        // Enumerate all payload files to copy.
        var files = Directory.EnumerateFiles(payloadDir, "*", SearchOption.AllDirectories)
            .Where(f => !ShouldSkipFile(f))
            .ToList();

        if (files.Count == 0)
        {
            throw new InvalidOperationException($"No setup payload files found in:\n{payloadDir}");
        }

        string? selfExe = Environment.ProcessPath;
        long totalBytes = 0;
        for (int i = 0; i < files.Count; i++)
        {
            string src = files[i];
            string rel = Path.GetRelativePath(payloadDir, src);
            string dest = Path.Combine(installDir, rel);

            // Avoid attempting to overwrite ourselves if run directly from inside installDir.
            if (!string.IsNullOrEmpty(selfExe) &&
                string.Equals(Path.GetFullPath(dest), Path.GetFullPath(selfExe), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? destDir = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            int pct = 18 + (int)Math.Round(((i + 1) / (double)files.Count) * 62.0);
            if (i == 0 || i % 10 == 0 || rel.Equals("NothingX.exe", StringComparison.OrdinalIgnoreCase))
            {
                progress?.Report(new InstallProgress(pct, $"Copying {Path.GetFileName(src)}…"));
            }

            CopyWithRetry(src, dest);
            totalBytes += new FileInfo(dest).Length;
        }

        // Write installed.mode marker and clean up any leftover portable.mode marker.
        progress?.Report(new InstallProgress(83, "Writing installed mode configuration…"));
        string portableMarker = Path.Combine(installDir, "portable.mode");
        if (File.Exists(portableMarker))
        {
            File.Delete(portableMarker);
        }
        File.WriteAllText(Path.Combine(installDir, "installed.mode"), "installed\r\n");

        // Ensure Start Menu & Desktop shortcuts.
        progress?.Report(new InstallProgress(88, "Creating shortcuts…"));
        if (createStartMenuShortcut)
        {
            string smDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                AppDisplayName);
            Directory.CreateDirectory(smDir);
            CreateShortcut(
                Path.Combine(smDir, $"{AppDisplayName}.lnk"),
                appExePath,
                "--installed",
                installDir,
                $"{appExePath},0",
                "Nothing X for Windows");
            if (File.Exists(uninstallerExePath))
            {
                CreateShortcut(
                    Path.Combine(smDir, $"Uninstall {AppDisplayName}.lnk"),
                    uninstallerExePath,
                    "--uninstall",
                    installDir,
                    $"{appExePath},0",
                    "Uninstall Nothing X for Windows");
            }
        }

        if (createDesktopShortcut)
        {
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            CreateShortcut(
                Path.Combine(desktopDir, $"{AppDisplayName}.lnk"),
                appExePath,
                "--installed",
                installDir,
                $"{appExePath},0",
                "Nothing X for Windows");
        }

        // Configure Launch on Windows Startup if requested.
        progress?.Report(new InstallProgress(93, launchOnStartup ? "Enabling Windows startup…" : "Updating startup settings…"));
        ConfigureStartup(appExePath, launchOnStartup);
        UpdateAppSettingsStartupFlag(launchOnStartup);

        // Register per-user Add / Remove Programs entry.
        progress?.Report(new InstallProgress(97, "Registering Windows uninstall entry…"));
        int sizeKb = (int)Math.Max(1, Math.Ceiling(totalBytes / 1024.0));
        RegisterUninstallEntry(options.Version, installDir, appExePath, uninstallerExePath, sizeKb);

        progress?.Report(new InstallProgress(100, "Installation complete."));
    }

    public static void Uninstall(string installDir, IProgress<InstallProgress>? progress)
    {
        installDir = Path.GetFullPath(installDir.Trim());

        progress?.Report(new InstallProgress(15, "Closing Nothing X…"));
        StopRunningApp();

        progress?.Report(new InstallProgress(35, "Removing startup entry…"));
        RemoveStartupEntry();

        progress?.Report(new InstallProgress(55, "Removing shortcuts…"));
        RemoveShortcuts();

        progress?.Report(new InstallProgress(75, "Removing uninstall registration…"));
        RemoveUninstallEntry();

        progress?.Report(new InstallProgress(90, "Deleting program files…"));
        DeleteNonLockedFiles(installDir);

        progress?.Report(new InstallProgress(100, "Uninstall complete."));
        ScheduleDirectoryCleanup(installDir);
    }

    public static void UninstallSilent(string installDir)
    {
        Uninstall(installDir, progress: null);
    }

    public static void LaunchInstalledApp(string installDir)
    {
        string exe = Path.Combine(installDir, "NothingX.exe");
        if (!File.Exists(exe)) return;

        Process.Start(new ProcessStartInfo(exe, "--installed")
        {
            WorkingDirectory = installDir,
            UseShellExecute = true
        });
    }

    public static bool IsWindowsLightTheme()
    {
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", writable: false);
            return key?.GetValue("AppsUseLightTheme") is int v && v == 1;
        }
        catch
        {
            return false;
        }
    }

    private static bool ShouldSkipFile(string path)
    {
        string name = Path.GetFileName(path);
        return name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
            || name.Equals("portable.mode", StringComparison.OrdinalIgnoreCase);
    }

    private static void CopyWithRetry(string src, string dest)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                File.Copy(src, dest, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 2)
            {
                Thread.Sleep(250);
            }
        }
    }

    private static void StopRunningApp()
    {
        foreach (string name in new[] { "NothingX" })
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.Kill(entireProcessTree: true);
                            p.WaitForExit(2000);
                        }
                    }
                    catch
                    {
                        // Ignore processes that exit mid-iteration or lack permissions.
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            catch
            {
                // Ignore process lookup errors.
            }
        }
        Thread.Sleep(250);
    }

    private static void ConfigureStartup(string appExePath, bool enabled)
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hive.CreateSubKey(RunKeyPath, writable: true);
        if (key is null) return;

        if (enabled)
        {
            key.SetValue(RunValueName, $"\"{appExePath}\" --installed --minimized", RegistryValueKind.String);
            ClearStartupApprovedBlock(hive);
        }
        else
        {
            key.DeleteValue(RunValueName, throwOnMissingValue: false);
            ClearStartupApprovedBlock(hive);
        }
    }

    private static void RemoveStartupEntry()
    {
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = hive.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(RunValueName, throwOnMissingValue: false);
            ClearStartupApprovedBlock(hive);
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }

    private static void ClearStartupApprovedBlock(RegistryKey hive)
    {
        try
        {
            using var approved = hive.OpenSubKey(StartupApprovedRunKeyPath, writable: true);
            approved?.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Ignore missing/locked StartupApproved key.
        }
    }

    private static void UpdateAppSettingsStartupFlag(bool enabled)
    {
        try
        {
            Directory.CreateDirectory(UserDataDir);
            string path = Path.Combine(UserDataDir, "settings.json");
            JsonObject obj;
            if (File.Exists(path))
            {
                obj = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject();
            }
            else
            {
                obj = new JsonObject();
            }
            obj["launchOnStartup"] = enabled;
            File.WriteAllText(path, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Non-fatal; Registry Run entry is still configured.
        }
    }

    private static void RegisterUninstallEntry(
        string version,
        string installDir,
        string appExePath,
        string uninstallerExePath,
        int estimatedSizeKb)
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hive.CreateSubKey(UninstallKeyPath, writable: true);
        if (key is null) return;

        key.SetValue("DisplayName", "Nothing X for Windows", RegistryValueKind.String);
        key.SetValue("DisplayVersion", version, RegistryValueKind.String);
        key.SetValue("Publisher", AppPublisher, RegistryValueKind.String);
        key.SetValue("DisplayIcon", $"{appExePath},0", RegistryValueKind.String);
        key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
        key.SetValue("UninstallString", $"\"{uninstallerExePath}\" --uninstall", RegistryValueKind.String);
        key.SetValue("QuietUninstallString", $"\"{uninstallerExePath}\" --uninstall --silent", RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", estimatedSizeKb, RegistryValueKind.DWord);
    }

    private static void RemoveUninstallEntry()
    {
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            hive.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch
        {
            // Ignore missing uninstall key.
        }
    }

    private static void RemoveShortcuts()
    {
        try
        {
            string desktopLnk = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                $"{AppDisplayName}.lnk");
            if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

            string smDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                AppDisplayName);
            if (Directory.Exists(smDir)) Directory.Delete(smDir, recursive: true);
        }
        catch
        {
            // Ignore shortcut cleanup errors.
        }
    }

    private static void DeleteNonLockedFiles(string installDir)
    {
        if (!Directory.Exists(installDir)) return;
        foreach (string file in Directory.EnumerateFiles(installDir, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
                // Locked files (current uninstaller & runtime) will be cleaned up after exit.
            }
        }
    }

    private static void ScheduleDirectoryCleanup(string installDir)
    {
        try
        {
            string escaped = installDir.Replace("\"", "");
            string args = $"/c ping -n 2 127.0.0.1 >nul & rmdir /s /q \"{escaped}\"";
            Process.Start(new ProcessStartInfo("cmd.exe", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch
        {
            // Non-fatal; files that could be removed are already gone.
        }
    }

    private static void CreateShortcut(
        string shortcutPath,
        string targetPath,
        string arguments,
        string workingDirectory,
        string iconLocation,
        string description)
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;

        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            if (shell is null) return;
            dynamic dynShell = shell;
            shortcut = dynShell.CreateShortcut(shortcutPath);
            if (shortcut is null) return;
            dynamic lnk = shortcut;
            lnk.TargetPath = targetPath;
            lnk.Arguments = arguments;
            lnk.WorkingDirectory = workingDirectory;
            lnk.IconLocation = iconLocation;
            lnk.Description = description;
            lnk.Save();
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }
}
