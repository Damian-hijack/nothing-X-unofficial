using System.Text.Json;

namespace NothingX.Core.Settings;

public sealed class AppSettings
{
    public string Theme { get; set; } = "dark"; // "dark" | "light"
    public bool AutoConnect { get; set; } = true;
    public bool StartMinimizedToTray { get; set; }
    public bool LaunchOnStartup { get; set; }
    public bool RememberLowLatencyPerDevice { get; set; } = true;
    public bool SimulatorMode { get; set; }
    public string PreferredSimulatorModelId { get; set; } = "cmf_buds_pro_2";
    public string LastDeviceMac { get; set; } = "";
    public string LastDeviceName { get; set; } = "";
    public int BatteryPollSeconds { get; set; } = 30;
    public Dictionary<string, bool> SavedLowLatencyByMac { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string GetDefaultDataDirectory(bool portableMode)
    {
        if (portableMode)
        {
            return Path.Combine(AppContext.BaseDirectory, "data");
        }
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NothingX");
    }

    public static AppSettings Load(string dataDirectory)
    {
        string path = Path.Combine(dataDirectory, "settings.json");
        if (!File.Exists(path))
        {
            return new AppSettings();
        }
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        string path = Path.Combine(dataDirectory, "settings.json");
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
