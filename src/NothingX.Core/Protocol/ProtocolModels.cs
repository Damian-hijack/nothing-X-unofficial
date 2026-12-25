using System.Text.Json.Serialization;

namespace NothingX.Core.Protocol;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AncMode
{
    Off,
    Transparency,
    NoiseCancellation
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AncStrength
{
    Low,
    Mid,
    High,
    Adaptive
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SpatialAudioMode
{
    Off = 0,
    HeadTracked = 1,
    Fixed = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EqSystemType
{
    Classic,       // 0xC01F / 0xF010 (Nothing Ear series)
    ListeningMode  // 0xC050 / 0xF01D (CMF series)
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeviceBrand
{
    Nothing,
    Cmf
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FormFactor
{
    InEarTws,
    OpenEar,
    Neckband,
    OverEar
}

public sealed record BatteryUnit(int Level, bool IsCharging, bool Connected)
{
    public static BatteryUnit Disconnected => new(0, false, false);
}

public sealed record BatteryState(
    BatteryUnit Left,
    BatteryUnit Right,
    BatteryUnit Case,
    BatteryUnit Stereo)
{
    public static BatteryState Empty => new(
        BatteryUnit.Disconnected,
        BatteryUnit.Disconnected,
        BatteryUnit.Disconnected,
        BatteryUnit.Disconnected);

    /// <summary>
    /// Community-verified inference (PROTOCOL.md, Ear (2) hardware test):
    /// when exactly one TWS earbud is present in the battery list, the other
    /// is inside the closed charging case.
    /// </summary>
    public string? SingleBudInCaseHint =>
        Stereo.Connected ? null :
        (Left.Connected && !Right.Connected) ? "Right bud likely in closed case" :
        (!Left.Connected && Right.Connected) ? "Left bud likely in closed case" :
        null;
}

public sealed record EqBand(byte FilterType, float GainDb, float FrequencyHz, float QFactor)
{
    public const byte LowShelf = 0;
    public const byte Peak = 1;
    public const byte HighShelf = 2;
}

public sealed record EqPresetOption(int Index, string Name, bool UsesDirac = false);

public sealed record GestureEntry(
    byte DeviceId,
    byte ButtonId,
    byte GestureType,
    byte ActionCode,
    string DeviceLabel,
    string GestureLabel,
    string ActionLabel);

public sealed record DualConnectedDevice(
    string MacAddress,
    string Name,
    bool IsConnected,
    bool IsCurrentHost = false);

public sealed record PacketLogEntry(
    DateTimeOffset Timestamp,
    string Direction, // AUTH | OPEN | TX | RX | PUSH | ACK | WARN | CLOSE | SIM
    string Summary,
    string Hex);

public sealed record PairedDeviceInfo(
    string Id,
    string Name,
    string MacAddress,
    bool IsConnected,
    bool SupportsNothingSpp,
    bool IsSimulated = false);

public sealed class FeatureFlags
{
    public bool Anc { get; init; } = true;
    public bool AdaptiveAnc { get; init; } = true;
    public bool PersonalizedAnc { get; init; }
    public bool CustomEq { get; init; } = true;
    public bool AdvancedEq { get; init; }
    public bool ThirdDriverEq { get; init; }
    public bool BassEnhance { get; init; }
    public bool ThreeStageBass { get; init; }
    public bool SpatialAudio { get; init; }
    public bool HeadTracking { get; init; }
    public bool DualConnection { get; init; }
    public bool InEarDetection { get; init; } = true;
    public bool LowLatency { get; init; } = true;
    public bool GesturesRead { get; init; } = true;
    public bool SmartDial { get; init; }
    public bool FindMyDevice { get; init; } = true;
    public bool CaseLed { get; init; }
    public bool PersonalSoundProfile { get; init; }
    public bool SuperMic { get; init; }
    public bool CallTransparency { get; init; }
    public bool WalkieTalkieMode { get; init; }
    public bool LongPowerMode { get; init; }
    public bool AntiLeakage { get; init; }
    public bool HasDirac { get; init; }
}

public sealed record CustomEqSpec(
    float FreqPeak, float QPeak,
    float FreqHigh, float QHigh,
    float FreqLow, float QLow)
{
    public static CustomEqSpec DefaultTws => new(1200f, 1.0f, 5000f, 0.7f, 100f, 0.7f);
}

public sealed class DeviceProfile
{
    public required string Id { get; init; }
    public required string ModelCode { get; init; }
    public required string DisplayName { get; init; }
    public required DeviceBrand Brand { get; init; }
    public required FormFactor FormFactor { get; init; }
    public required EqSystemType EqSystem { get; init; }
    public required string[] ColorVariants { get; init; }
    public required string[] NamePatterns { get; init; }
    public string[] SerialPrefixes { get; init; } = [];
    public string[] SerialSkus { get; init; } = [];
    public string[] ExtraModelCodes { get; init; } = [];
    public CustomEqSpec CustomEqSpec { get; init; } = CustomEqSpec.DefaultTws;
    public required EqPresetOption[] Presets { get; init; }
    public required FeatureFlags Features { get; init; }
    public string VerificationStatus { get; init; } = "Community-derived";
    public string Notes { get; init; } = string.Empty;
}

public sealed class DeviceStateSnapshot
{
    public bool IsConnected { get; set; }
    public bool IsSimulated { get; set; }
    public string ConnectionStatus { get; set; } = "Disconnected";
    public string DeviceName { get; set; } = "No Device Connected";
    public string MacAddress { get; set; } = "";
    public string ModelCode { get; set; } = "UNKNOWN";
    public string SerialNumber { get; set; } = "";
    public string FirmwareVersion { get; set; } = "";
    public string ProfileId { get; set; } = "generic";
    public DeviceProfile? Profile { get; set; }

    public BatteryState Battery { get; set; } = BatteryState.Empty;
    public AncMode AncMode { get; set; } = AncMode.Off;
    public AncStrength AncStrength { get; set; } = AncStrength.High;
    public bool PersonalizedAnc { get; set; }

    public int EqPresetIndex { get; set; }
    public float CustomBass { get; set; }
    public float CustomMid { get; set; }
    public float CustomTreble { get; set; }
    public bool AdvancedEqEnabled { get; set; }
    public List<EqBand> AdvancedEqBands { get; set; } = [];

    public bool BassEnhanceEnabled { get; set; }
    public int BassEnhanceLevel { get; set; } = 1; // 1..5
    public SpatialAudioMode SpatialAudioMode { get; set; } = SpatialAudioMode.Off;

    public bool InEarDetection { get; set; } = true;
    public bool LowLatencyMode { get; set; }
    public bool DualConnectionEnabled { get; set; }
    public bool DualConnectionStatusKnown { get; set; }
    public List<DualConnectedDevice> DualDevices { get; set; } = [];

    public bool PersonalSoundProfileEnabled { get; set; }
    public string SoundProfileId { get; set; } = "";
    public bool CaseLedEnabled { get; set; }
    public bool SuperMicEnabled { get; set; }
    public bool CallTransparencyEnabled { get; set; }
    public bool WalkieTalkieEnabled { get; set; }
    public bool LongPowerModeEnabled { get; set; }
    public bool IsRingingLeft { get; set; }
    public bool IsRingingRight { get; set; }
    public bool IsRingingHeadphone { get; set; }

    public List<GestureEntry> Gestures { get; set; } = [];
    public DateTimeOffset LastUpdated { get; set; } = DateTimeOffset.UtcNow;
}
