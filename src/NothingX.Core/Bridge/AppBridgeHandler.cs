using System.Text.Json;
using NothingX.Core.Devices;
using NothingX.Core.Protocol;
using NothingX.Core.Settings;
using NothingX.Core.Transport;

namespace NothingX.Core.Bridge;

public sealed record BridgeRequest(string Id, string Action, JsonElement? Payload);

public sealed record BridgeResponse(string Id, bool Ok, object? Data, string? Error = null);

/// <summary>
/// Shared JSON-RPC dispatcher between the WebView2 UI and NothingDeviceSession.
/// Allows full protocol and UI-contract testing without Windows or WebView2.
/// </summary>
public sealed class AppBridgeHandler
{
    private readonly NothingDeviceSession _session;
    private readonly AppSettings _settings;
    private readonly string _dataDirectory;
    private readonly Action<bool>? _setStartupAction;
    private readonly Action<string>? _setThemeAction;
    private readonly Action? _openBtSettingsAction;
    private readonly Func<bool, INothingTransport> _transportFactory;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public AppBridgeHandler(
        NothingDeviceSession session,
        AppSettings settings,
        string dataDirectory,
        Func<bool, INothingTransport> transportFactory,
        Action<bool>? setStartupAction = null,
        Action<string>? setThemeAction = null,
        Action? openBtSettingsAction = null)
    {
        _session = session;
        _settings = settings;
        _dataDirectory = dataDirectory;
        _transportFactory = transportFactory;
        _setStartupAction = setStartupAction;
        _setThemeAction = setThemeAction;
        _openBtSettingsAction = openBtSettingsAction;
    }

    public async Task<BridgeResponse> HandleAsync(string rawJson, CancellationToken ct = default)
    {
        BridgeRequest? req;
        try
        {
            req = JsonSerializer.Deserialize<BridgeRequest>(rawJson, JsonOptions);
        }
        catch (Exception ex)
        {
            return new BridgeResponse("", false, null, $"Invalid JSON: {ex.Message}");
        }

        if (req is null || string.IsNullOrWhiteSpace(req.Action))
        {
            return new BridgeResponse(req?.Id ?? "", false, null, "Missing action.");
        }

        try
        {
            var p = req.Payload;
            object? data = req.Action switch
            {
                "getState" => _session.State,
                "getCatalog" => DeviceCatalog.All,
                "getSettings" => _settings,
                "getLogs" => _session.GetLogs(),
                "clearLogs" => Do(() => _session.ClearLogs()),
                "discoverDevices" => await DiscoverDevicesAsync(ct).ConfigureAwait(false),
                "connect" => await ConnectFromPayloadAsync(p, ct).ConfigureAwait(false),
                "disconnect" => await DoAsync(() => _session.DisconnectAsync()).ConfigureAwait(false),
                "refreshAll" => await DoAsync(() => _session.RefreshAllAsync(ct)).ConfigureAwait(false),
                "setAnc" => await _session.SetAncAsync(
                    Enum.Parse<AncMode>(GetString(p, "mode", "Off"), true),
                    Enum.Parse<AncStrength>(GetString(p, "strength", "High"), true), ct).ConfigureAwait(false),
                "setEqPreset" => await _session.SetEqPresetAsync(GetInt(p, "index", 0), ct).ConfigureAwait(false),
                "setCustomEq" => await _session.SetCustomEqAsync(
                    GetFloat(p, "bass", 0), GetFloat(p, "mid", 0), GetFloat(p, "treble", 0), ct).ConfigureAwait(false),
                "setAdvancedEqEnabled" => await _session.SetAdvancedEqEnabledAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setAdvancedEqBands" => await SetAdvancedBandsAsync(p, ct).ConfigureAwait(false),
                "setBassEnhance" => await _session.SetEnhancedBassAsync(GetBool(p, "enabled"), GetInt(p, "level", 1), ct).ConfigureAwait(false),
                "setSpatialAudio" => await _session.SetSpatialAudioAsync(
                    Enum.Parse<SpatialAudioMode>(GetString(p, "mode", "Off"), true), ct).ConfigureAwait(false),
                "setInEar" => await _session.SetInEarDetectionAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setLowLatency" => await _session.SetLowLatencyAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setPersonalizedAnc" => await _session.SetPersonalizedAncAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setPersonalSoundProfile" => await _session.SetPersonalSoundProfileAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setDualEnable" => await _session.SetDualConnectionEnabledAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setDualConnect" => await _session.SetDualDeviceConnectedAsync(
                    GetString(p, "mac", ""), GetBool(p, "connect"), ct).ConfigureAwait(false),
                "setCaseLed" => await _session.SetCaseLedAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setSuperMic" => await _session.SetSuperMicAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setCallTransparency" => await _session.SetCallTransparencyAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setWalkieTalkie" => await _session.SetWalkieTalkieAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "setLongPower" => await _session.SetLongPowerModeAsync(GetBool(p, "enabled"), ct).ConfigureAwait(false),
                "ring" => await _session.RingAsync(GetString(p, "target", "left"), GetBool(p, "start"), ct).ConfigureAwait(false),
                "openBluetoothSettings" => Do(() => _openBtSettingsAction?.Invoke()),
                "updateSettings" => UpdateSettings(p),
                _ => throw new InvalidOperationException($"Unknown action: {req.Action}")
            };

            return new BridgeResponse(req.Id, true, data);
        }
        catch (Exception ex)
        {
            return new BridgeResponse(req.Id, false, null, ex.Message);
        }
    }

    private async Task<IReadOnlyList<PairedDeviceInfo>> DiscoverDevicesAsync(CancellationToken ct)
    {
        // Always scan real Bluetooth unless the user explicitly enabled SimulatorMode in Settings.
        // Clicking a temporary Demo preview card must never hide real paired earbuds.
        await using var tempTransport = _transportFactory(_settings.SimulatorMode);
        try
        {
            return await tempTransport.DiscoverDevicesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _session.AddDiagnosticLog("WARN", $"Bluetooth scan error: {ex.Message}");
            throw;
        }
    }

    private async Task<object> ConnectFromPayloadAsync(JsonElement? p, CancellationToken ct)
    {
        bool hasExplicitSim = p is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty("simulated", out var s);
        bool useSim = hasExplicitSim
            ? p!.Value.GetProperty("simulated").GetBoolean()
            : _settings.SimulatorMode;

        // Only turn OFF persisted SimulatorMode when connecting to a real device.
        // One-off Demo catalog clicks stay temporary and never lock the app out of live Bluetooth.
        if (!useSim && _settings.SimulatorMode)
        {
            _settings.SimulatorMode = false;
            _settings.Save(_dataDirectory);
        }

        string id = GetString(p, "id", useSim ? $"sim:{_settings.PreferredSimulatorModelId}" : "");
        string name = GetString(p, "name", "Nothing Device");
        string mac = GetString(p, "macAddress", "");

        var device = new PairedDeviceInfo(id, name, mac, false, true, useSim);
        await _session.ConnectWithTransportAsync(_transportFactory(useSim), device, ct).ConfigureAwait(false);

        if (!useSim)
        {
            _settings.LastDeviceMac = mac;
            _settings.LastDeviceName = name;
            _settings.Save(_dataDirectory);
        }
        return _session.State;
    }

    private async Task<bool> SetAdvancedBandsAsync(JsonElement? p, CancellationToken ct)
    {
        if (p is not { ValueKind: JsonValueKind.Object } obj || !obj.TryGetProperty("bands", out var arr))
        {
            return false;
        }
        var bands = JsonSerializer.Deserialize<List<EqBand>>(arr.GetRawText(), JsonOptions) ?? [];
        return await _session.SetAdvancedEqBandsAsync(bands, ct).ConfigureAwait(false);
    }

    private AppSettings UpdateSettings(JsonElement? p)
    {
        if (p is { ValueKind: JsonValueKind.Object } obj)
        {
            if (obj.TryGetProperty("theme", out var t))
            {
                _settings.Theme = t.GetString() == "light" ? "light" : "dark";
                _setThemeAction?.Invoke(_settings.Theme);
            }
            if (obj.TryGetProperty("autoConnect", out var ac)) _settings.AutoConnect = ac.GetBoolean();
            if (obj.TryGetProperty("startMinimizedToTray", out var sm)) _settings.StartMinimizedToTray = sm.GetBoolean();
            if (obj.TryGetProperty("launchOnStartup", out var ls))
            {
                bool enable = ls.GetBoolean();
                _setStartupAction?.Invoke(enable);
                _settings.LaunchOnStartup = enable;
            }
            if (obj.TryGetProperty("rememberLowLatencyPerDevice", out var rl)) _settings.RememberLowLatencyPerDevice = rl.GetBoolean();
            if (obj.TryGetProperty("simulatorMode", out var sim))
            {
                _settings.SimulatorMode = sim.GetBoolean();
                _session.AttachTransport(_transportFactory(_settings.SimulatorMode));
            }
            if (obj.TryGetProperty("preferredSimulatorModelId", out var pm))
            {
                _settings.PreferredSimulatorModelId = pm.GetString() ?? _settings.PreferredSimulatorModelId;
            }
            _settings.Save(_dataDirectory);
        }
        return _settings;
    }

    private static object? Do(Action action) { action(); return new { ok = true }; }
    private static async Task<object?> DoAsync(Func<Task> action) { await action().ConfigureAwait(false); return new { ok = true }; }

    private static string GetString(JsonElement? p, string prop, string fallback)
        => p is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(prop, out var v) ? v.GetString() ?? fallback : fallback;

    private static bool GetBool(JsonElement? p, string prop)
        => p is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(prop, out var v) && v.GetBoolean();

    private static int GetInt(JsonElement? p, string prop, int fallback)
        => p is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(prop, out var v) && v.TryGetInt32(out int i) ? i : fallback;

    private static float GetFloat(JsonElement? p, string prop, float fallback)
        => p is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(prop, out var v) && v.TryGetSingle(out float f) ? f : fallback;
}
