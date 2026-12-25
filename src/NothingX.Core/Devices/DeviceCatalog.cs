using System.Text.Json;
using System.Text.Json.Serialization;
using NothingX.Core.Protocol;

namespace NothingX.Core.Devices;

/// <summary>
/// Full hardware catalog covering 20 Nothing and CMF audio models, plus pluggable
/// user JSON profile overrides (inspired by ezvk/nadamas).
///
/// Detection precedence (fixes CMF Buds 2 Plus SKU-misidentification bug reported in BudsLink#14):
/// 1. 0xC01C Model ID (exact, e.g. B184, B187, B172, B179)
/// 2. Serial number prefix (e.g. M3 -> Headphone (1) B170)
/// 3. Serial number SKU code (SH / 13 prefix offset [4..6])
/// 4. Paired Bluetooth device name pattern fallback
/// </summary>
public static class DeviceCatalog
{
    private static readonly EqPresetOption[] ClassicEarPresets =
    [
        new(0, "Balanced"),
        new(1, "Voice"),
        new(2, "More Treble"),
        new(3, "More Bass"),
        new(5, "Custom")
    ];

    private static readonly EqPresetOption[] CmfDiracPresets =
    [
        new(0, "Dirac Opteo", UsesDirac: true),
        new(1, "Rock"),
        new(2, "Electronic"),
        new(3, "Pop"),
        new(4, "Enhance Vocals"),
        new(5, "Classical"),
        new(6, "Custom")
    ];

    private static readonly EqPresetOption[] CmfNoDiracPresets =
    [
        new(3, "Pop"),
        new(1, "Rock"),
        new(2, "Electronic"),
        new(4, "Enhance Vocals"),
        new(5, "Classical"),
        new(6, "Custom")
    ];

    private static readonly EqPresetOption[] HeadphonePresets =
    [
        new(0, "Balanced"),
        new(1, "Pop"),
        new(2, "Rock"),
        new(3, "Electronic"),
        new(4, "Enhance Vocals"),
        new(5, "Classical"),
        new(6, "Custom")
    ];

    private static readonly List<DeviceProfile> BuiltInProfiles =
    [
        // --- Nothing Audio ---
        new DeviceProfile
        {
            Id = "ear_1", ModelCode = "B181", DisplayName = "Nothing Ear (1)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["White", "Black"], NamePatterns = ["ear (1)", "nothing ear (1)"],
            SerialSkus = ["01", "02", "03", "04"],
            Presets = [new(0, "Balanced"), new(1, "More Treble"), new(2, "More Bass"), new(3, "Voice")],
            Features = new FeatureFlags { Anc = true, AdaptiveAnc = false, CustomEq = false, CaseLed = true, InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true },
            VerificationStatus = "Community-verified",
            Notes = "Only model supporting Charging Case LED toggle (0xC017/0xF00D)."
        },
        new DeviceProfile
        {
            Id = "ear_stick", ModelCode = "B157", DisplayName = "Nothing Ear (stick)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["White"], NamePatterns = ["ear (stick)", "nothing ear (stick)"],
            SerialSkus = ["14", "15", "16"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags { Anc = false, AdaptiveAnc = false, CustomEq = true, InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true },
            VerificationStatus = "Community-verified",
            Notes = "Half-in-ear design with no ANC hardware."
        },
        new DeviceProfile
        {
            Id = "ear_2", ModelCode = "B155", DisplayName = "Nothing Ear (2)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["White", "Black"], NamePatterns = ["ear (2)", "nothing ear (2)"],
            SerialSkus = ["17", "18", "19", "27", "28", "29"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, PersonalizedAnc = true, CustomEq = true,
                DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true, PersonalSoundProfile = true, GesturesRead = true
            },
            VerificationStatus = "Hardware-verified",
            Notes = "Battery, ANC, EQ, latency, personalized ANC, Mimi on/off, firmware, serial, and gestures confirmed on hardware."
        },
        new DeviceProfile
        {
            Id = "ear_2024", ModelCode = "B171", DisplayName = "Nothing Ear",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Black", "White"], NamePatterns = ["nothing ear"],
            SerialSkus = ["61", "62", "69", "70", "74", "75"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, PersonalizedAnc = true, CustomEq = true,
                AdvancedEq = true, BassEnhance = true, DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true, PersonalSoundProfile = true, GesturesRead = true
            },
            VerificationStatus = "Community-verified",
            Notes = "2024 flagship Nothing Ear with 8-band Advanced Parametric EQ."
        },
        new DeviceProfile
        {
            Id = "ear_a", ModelCode = "B162", DisplayName = "Nothing Ear (a)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Black", "White", "Yellow"], NamePatterns = ["ear (a)", "nothing ear (a)"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true
            },
            VerificationStatus = "Hardware-verified",
            Notes = "Bass Enhance, ANC, and EQ confirmed across community apps."
        },
        new DeviceProfile
        {
            Id = "ear_open", ModelCode = "B174", DisplayName = "Nothing Ear (open)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.OpenEar, EqSystem = EqSystemType.Classic,
            ColorVariants = ["White"], NamePatterns = ["ear (open)", "nothing ear (open)"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags
            {
                Anc = false, AdaptiveAnc = false, CustomEq = true, BassEnhance = true,
                DualConnection = true, InEarDetection = false, LowLatency = true,
                FindMyDevice = true, GesturesRead = true, AntiLeakage = true
            },
            VerificationStatus = "Community-derived",
            Notes = "Open-ear design without ANC or in-ear detection."
        },
        new DeviceProfile
        {
            Id = "ear_3", ModelCode = "B173", DisplayName = "Nothing Ear (3)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Black", "White"], NamePatterns = ["ear (3)", "nothing ear (3)"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, AdvancedEq = true,
                BassEnhance = true, SpatialAudio = true, DualConnection = true, InEarDetection = true,
                LowLatency = true, FindMyDevice = true,
                SuperMic = true, GesturesRead = true
            },
            VerificationStatus = "Hardware-verified",
            Notes = "Confirmed Spatial Audio & Super Mic (0xC05E/0xF05F)."
        },
        new DeviceProfile
        {
            Id = "ear_3a", ModelCode = "B189", DisplayName = "Nothing Ear (3a)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Black", "White", "Silver"], NamePatterns = ["ear (3a)", "nothing ear (3a)"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                ThreeStageBass = true, SpatialAudio = true, DualConnection = true, InEarDetection = true,
                LowLatency = true, FindMyDevice = true, GesturesRead = true
            },
            VerificationStatus = "Hardware-verified (nadamas)",
            Notes = "Three-stage Bass Enhance, Spatial Audio, and read-only gesture mapping."
        },
        new DeviceProfile
        {
            Id = "headphone_1", ModelCode = "B170", DisplayName = "Nothing Headphone (1)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.OverEar, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Black", "Silver"], NamePatterns = ["headphone (1)", "nothing headphone (1)"],
            SerialPrefixes = ["M3"],
            Presets = HeadphonePresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, AdvancedEq = true,
                BassEnhance = true, SpatialAudio = true, HeadTracking = true,
                DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true
            },
            VerificationStatus = "Partially verified",
            Notes = "Reports single over-ear battery via device ID 0x06. Supports head-tracked Spatial Audio."
        },
        new DeviceProfile
        {
            Id = "headphone_a", ModelCode = "B192", DisplayName = "Nothing Headphone (a)",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.OverEar, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Black", "White"], NamePatterns = ["headphone (a)", "nothing headphone (a)"],
            Presets = HeadphonePresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                SpatialAudio = true, DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true
            },
            VerificationStatus = "Community-derived",
            Notes = "Single over-ear battery reporting and Spatial Audio supported."
        },
        new DeviceProfile
        {
            Id = "headphone_1_pro", ModelCode = "B186", DisplayName = "Nothing Headphone (1) Pro",
            Brand = DeviceBrand.Nothing, FormFactor = FormFactor.OverEar, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Black", "Titanium"], NamePatterns = ["headphone (1) pro"],
            Presets = HeadphonePresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, AdvancedEq = true,
                ThirdDriverEq = true, BassEnhance = true, ThreeStageBass = true,
                SpatialAudio = true, HeadTracking = true, DualConnection = true, InEarDetection = true,
                LowLatency = true, FindMyDevice = true, GesturesRead = true
            },
            VerificationStatus = "Community-derived",
            Notes = "Supports Precision/Third-Driver EQ (0xC06C/0xC06D)."
        },

        // --- CMF by Nothing ---
        new DeviceProfile
        {
            Id = "cmf_buds_pro", ModelCode = "B163", DisplayName = "CMF Buds Pro",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Dark Grey", "Light Grey", "Orange"], NamePatterns = ["cmf buds pro"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags { Anc = true, AdaptiveAnc = false, CustomEq = true, BassEnhance = true, InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true },
            VerificationStatus = "Community-verified"
        },
        new DeviceProfile
        {
            Id = "cmf_buds", ModelCode = "B168", DisplayName = "CMF Buds",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.ListeningMode,
            ColorVariants = ["Dark Grey", "Light Grey", "Orange"], NamePatterns = ["cmf buds"],
            Presets = CmfDiracPresets,
            Features = new FeatureFlags { Anc = true, AdaptiveAnc = false, CustomEq = true, BassEnhance = true, DualConnection = true, InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true, HasDirac = true },
            VerificationStatus = "Community-verified"
        },
        new DeviceProfile
        {
            Id = "cmf_neckband_pro", ModelCode = "B164", DisplayName = "CMF Neckband Pro",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.Neckband, EqSystem = EqSystemType.Classic,
            ColorVariants = ["Dark Grey", "Light Grey", "Orange"], NamePatterns = ["neckband pro", "cmf neckband"],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags { Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true, SpatialAudio = true, DualConnection = true, InEarDetection = false, LowLatency = true, FindMyDevice = true, GesturesRead = true },
            VerificationStatus = "Community-verified",
            Notes = "Single battery reporting via device ID 0x06."
        },
        new DeviceProfile
        {
            Id = "cmf_buds_pro_2", ModelCode = "B172", ExtraModelCodes = ["B187"], DisplayName = "CMF Buds Pro 2",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.ListeningMode,
            ColorVariants = ["Dark Grey", "Light Grey", "Orange", "Blue"], NamePatterns = ["cmf buds pro 2", "buds pro 2"],
            Presets = CmfDiracPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                SpatialAudio = true, DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true, SmartDial = true, GesturesRead = true, HasDirac = true
            },
            VerificationStatus = "Hardware-verified (B172 & B187)",
            Notes = "Includes Charging Case Smart Dial (deviceId 0x04). Uses 6-byte ANC payload and payload-only CRC on B187 firmware."
        },
        new DeviceProfile
        {
            Id = "cmf_buds_2", ModelCode = "B179", DisplayName = "CMF Buds 2",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.ListeningMode,
            ColorVariants = ["Dark Grey", "Light Green", "Orange"], NamePatterns = ["cmf buds 2"],
            Presets = CmfDiracPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                SpatialAudio = true, DualConnection = true, InEarDetection = true,
                LowLatency = true, FindMyDevice = true, GesturesRead = true, HasDirac = true
            },
            VerificationStatus = "Hardware-verified",
            Notes = "Dirac Opteo tuning enabled; spatial audio verified."
        },
        new DeviceProfile
        {
            Id = "cmf_buds_2_plus", ModelCode = "B184", DisplayName = "CMF Buds 2 Plus",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.ListeningMode,
            ColorVariants = ["Blue", "Light Grey"], NamePatterns = ["cmf buds 2 plus", "buds2 plus"],
            Presets = CmfNoDiracPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true,
                GesturesRead = true, HasDirac = false
            },
            VerificationStatus = "Hardware-verified (BudsLink#14 & ear-tray)",
            Notes = "NO Dirac Opteo tuning (defaults to Pop). Identified via 0xC01C because SKU lookup misidentifies B184 as Ear (1)."
        },
        new DeviceProfile
        {
            Id = "cmf_buds_2a", ModelCode = "B185", DisplayName = "CMF Buds 2a",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.InEarTws, EqSystem = EqSystemType.ListeningMode,
            ColorVariants = ["Dark Grey", "Light Grey", "Orange"], NamePatterns = ["cmf buds 2a"],
            Presets = CmfDiracPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                DualConnection = true, InEarDetection = true, LowLatency = true,
                FindMyDevice = true, GesturesRead = true, HasDirac = true
            },
            VerificationStatus = "Community-verified",
            Notes = "Includes Dirac tuning preset."
        },
        new DeviceProfile
        {
            Id = "cmf_headphone_pro", ModelCode = "B175", DisplayName = "CMF Headphone Pro",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.OverEar, EqSystem = EqSystemType.ListeningMode,
            ColorVariants = ["Dark Grey", "Light Grey", "Mint"], NamePatterns = ["cmf headphone pro"],
            Presets = HeadphonePresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, BassEnhance = true,
                SpatialAudio = true, DualConnection = true,
                InEarDetection = true, LowLatency = true, FindMyDevice = true, GesturesRead = true
            },
            VerificationStatus = "Partially verified",
            Notes = "Single battery reporting via device ID 0x06. Spatial Audio Concert/Cinema supported."
        },
        new DeviceProfile
        {
            Id = "cmf_clip_pro", ModelCode = "B195", DisplayName = "CMF Clip Pro",
            Brand = DeviceBrand.Cmf, FormFactor = FormFactor.OpenEar, EqSystem = EqSystemType.ListeningMode,
            ColorVariants = ["Dark Grey", "Orange"], NamePatterns = ["cmf clip pro", "clip pro"],
            Presets = CmfNoDiracPresets,
            Features = new FeatureFlags
            {
                Anc = false, AdaptiveAnc = false, CustomEq = true, BassEnhance = true,
                ThreeStageBass = true, DualConnection = true, InEarDetection = false,
                LowLatency = true, FindMyDevice = true, GesturesRead = true, AntiLeakage = true
            },
            VerificationStatus = "Community-derived",
            Notes = "Open-ear clip design; three-stage bass enhancement."
        }
    ];

    private static readonly List<DeviceProfile> Profiles = [.. BuiltInProfiles];

    public static IReadOnlyList<DeviceProfile> All => Profiles;

    public static DeviceProfile? FindById(string id)
        => Profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public static DeviceProfile Resolve(string? modelCode, string? serialNumber, string? deviceName)
    {
        // 1. Exact Model ID from 0xC01C (highest reliability)
        if (!string.IsNullOrWhiteSpace(modelCode))
        {
            var normalized = modelCode.Trim().ToUpperInvariant();
            var match = Profiles.FirstOrDefault(p =>
                string.Equals(p.ModelCode, normalized, StringComparison.OrdinalIgnoreCase) ||
                p.ExtraModelCodes.Any(x => string.Equals(x, normalized, StringComparison.OrdinalIgnoreCase)));
            if (match is not null)
            {
                return match;
            }
        }

        // 2. Serial prefix (e.g. Headphone (1) "M3...")
        if (!string.IsNullOrWhiteSpace(serialNumber))
        {
            var sn = serialNumber.Trim().ToUpperInvariant();
            var prefixMatch = Profiles.FirstOrDefault(p =>
                p.SerialPrefixes.Any(prefix => sn.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
            if (prefixMatch is not null)
            {
                return prefixMatch;
            }

            // 3. SKU code from SH/13 serial numbers (offset [4..6])
            if ((sn.StartsWith("SH") || sn.StartsWith("13")) && sn.Length >= 6)
            {
                string sku = sn[4..6];
                var skuMatch = Profiles.FirstOrDefault(p => p.SerialSkus.Contains(sku));
                if (skuMatch is not null)
                {
                    return skuMatch;
                }
            }
        }

        // 4. Device name pattern fallback (longest match wins so "CMF Buds Pro 2" beats "CMF Buds")
        if (!string.IsNullOrWhiteSpace(deviceName))
        {
            string lower = deviceName.Trim().ToLowerInvariant();
            var nameMatch = Profiles
                .SelectMany(p => p.NamePatterns.Select(pat => (Profile: p, Pattern: pat.ToLowerInvariant())))
                .Where(x => lower.Contains(x.Pattern))
                .OrderByDescending(x => x.Pattern.Length)
                .Select(x => x.Profile)
                .FirstOrDefault();
            if (nameMatch is not null)
            {
                return nameMatch;
            }
        }

        // Fallback generic profile (safe minimal controls)
        return new DeviceProfile
        {
            Id = "generic_nothing",
            ModelCode = string.IsNullOrWhiteSpace(modelCode) ? "UNKNOWN" : modelCode.Trim().ToUpperInvariant(),
            DisplayName = string.IsNullOrWhiteSpace(deviceName) ? "Nothing / CMF Audio Device" : deviceName,
            Brand = (deviceName?.Contains("cmf", StringComparison.OrdinalIgnoreCase) ?? false) ? DeviceBrand.Cmf : DeviceBrand.Nothing,
            FormFactor = FormFactor.InEarTws,
            EqSystem = EqSystemType.Classic,
            ColorVariants = ["Default"],
            NamePatterns = [],
            Presets = ClassicEarPresets,
            Features = new FeatureFlags
            {
                Anc = true, AdaptiveAnc = true, CustomEq = true, InEarDetection = true,
                LowLatency = true, FindMyDevice = true, GesturesRead = true
            },
            VerificationStatus = "Generic profile",
            Notes = "Unknown model code — showing safe generic SPP controls. Add a custom JSON profile under profiles/ to tailor capabilities."
        };
    }

    /// <summary>
    /// Loads optional user JSON profile overrides from disk (e.g. %LocalAppData%\NothingX\profiles\).
    /// Inspired by ezvk/nadamas pluggable model profiles.
    /// </summary>
    public static int LoadCustomProfilesFromDirectory(string directoryPath)
    {
        if (!Directory.Exists(directoryPath))
        {
            return 0;
        }

        var jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        int loaded = 0;
        foreach (string file in Directory.EnumerateFiles(directoryPath, "*.json"))
        {
            try
            {
                var profile = JsonSerializer.Deserialize<DeviceProfile>(File.ReadAllText(file), jsonOptions);
                if (profile is null || string.IsNullOrWhiteSpace(profile.Id))
                {
                    continue;
                }
                int existingIdx = Profiles.FindIndex(p => string.Equals(p.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
                if (existingIdx >= 0)
                {
                    Profiles[existingIdx] = profile;
                }
                else
                {
                    Profiles.Add(profile);
                }
                loaded++;
            }
            catch
            {
                // Ignore malformed user override files without crashing app startup.
            }
        }
        return loaded;
    }

    public static void ResetToBuiltIn()
    {
        Profiles.Clear();
        Profiles.AddRange(BuiltInProfiles);
    }
}
