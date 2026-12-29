using Microsoft.Win32;

namespace NothingX.App;

/// <summary>
/// Manages per-user Windows login autostart via HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
/// No administrator elevation required.
/// </summary>
public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string AppValueName = "NothingXForWindows";

    public static void SetEnabled(bool enabled, bool installedMode = false, bool clearApprovedBlock = true)
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hive.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Unable to open Windows Startup registry key.");

        if (enabled)
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
            {
                throw new InvalidOperationException("Unable to resolve executable path for Windows Startup.");
            }

            string command = BuildCommandLine(exe, installedMode);
            key.SetValue(AppValueName, command, RegistryValueKind.String);

            if (clearApprovedBlock)
            {
                ClearStartupApprovedBlock(hive);
            }
        }
        else
        {
            key.DeleteValue(AppValueName, throwOnMissingValue: false);
            ClearStartupApprovedBlock(hive);
        }
    }

    /// <summary>
    /// Refreshes the Run entry path when Launch on Startup is already enabled (e.g. after moving
    /// or upgrading a portable EXE) without overriding a user's manual Task Manager disable.
    /// </summary>
    public static void SyncEnabledPath(bool installedMode)
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return;

        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hive.CreateSubKey(RunKeyPath, writable: true);
        if (key is null) return;

        string expected = BuildCommandLine(exe, installedMode);
        string? current = key.GetValue(AppValueName) as string;
        if (!string.Equals(current, expected, StringComparison.OrdinalIgnoreCase))
        {
            key.SetValue(AppValueName, expected, RegistryValueKind.String);
        }
    }

    public static bool IsEnabled()
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hive.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(AppValueName) is string s && !string.IsNullOrWhiteSpace(s);
    }

    public static bool IsDisabledByTaskManager()
    {
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var approved = hive.OpenSubKey(StartupApprovedRunKeyPath, writable: false);
            if (approved?.GetValue(AppValueName) is byte[] bytes && bytes.Length > 0)
            {
                // Even values (0x02/0x06) mean enabled; odd values (0x03/0x07) mean disabled by user/Windows.
                return (bytes[0] & 0x01) == 1;
            }
        }
        catch
        {
            // Ignore read errors on restricted systems.
        }
        return false;
    }

    internal static string BuildCommandLine(string exePath, bool installedMode)
    {
        string modeFlag = installedMode ? "--installed" : "--portable";
        return $"\"{exePath}\" {modeFlag} --minimized";
    }

    private static void ClearStartupApprovedBlock(RegistryKey hive)
    {
        try
        {
            using var approved = hive.OpenSubKey(StartupApprovedRunKeyPath, writable: true);
            approved?.DeleteValue(AppValueName, throwOnMissingValue: false);
        }
        catch
        {
            // StartupApproved may not exist or be writable on some locked-down profiles.
        }
    }
}
