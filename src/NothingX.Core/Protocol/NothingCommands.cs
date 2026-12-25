namespace NothingX.Core.Protocol;

/// <summary>
/// Nothing / CMF Bluetooth Classic SPP (RFCOMM) protocol constants and command IDs.
/// Clean-room compilation of community-verified wire facts from:
/// - radiance-project/ear-web (AGPL-3.0)
/// - DaanHessen/earctl (AGPL-3.0)
/// - maniacx/BudsLink (GPL-3.0, live hardware traces)
/// - ezvk/nadamas (MIT, verified codec/ANC/gesture behaviors)
/// - Zyrecx/noctalia-plugins (clean-room PROTOCOL.md)
/// </summary>
public static class NothingCommands
{
    /// <summary>Nothing / CMF custom RFCOMM SPP Service Class UUID.</summary>
    public static readonly Guid SppServiceUuid = Guid.Parse("aeac4a03-dff5-498f-843a-34487cf133eb");

    /// <summary>Optional Fast Pair service UUID used as a fallback hint during discovery.</summary>
    public static readonly Guid FastPairServiceUuid = Guid.Parse("df21fe2c-2515-4fdb-8886-f12c4d67927c");

    // Frame constants
    public const byte SyncByte = 0x55;
    public const byte DefaultFlags = 0x60;   // Requests, responses, acks (bit 0x20 set => CRC present)
    public const byte PushCrcFlags = 0x20;   // Unsolicited push with CRC (newer CMF models)
    public const byte PushNoCrcFlags = 0x00; // Unsolicited push without CRC (seen on B187)
    public const byte CrcFlagMask = 0x20;
    public const byte ProtocolVersion = 0x01;
    public const int HeaderLength = 8;
    public const int CrcLength = 2;
    public const int MaxPayloadLength = 4096;

    // --- Read requests (0xC0xx -> response 0x40xx) ---
    public const ushort ReadFindState = 0xC002;
    public const ushort ReadSerial = 0xC006;
    public const ushort ReadBattery = 0xC007;
    public const ushort ReadInEar = 0xC00E;
    public const ushort ReadLedCaseColor = 0xC017;
    public const ushort ReadGestures = 0xC018;
    public const ushort ReadModelId = 0xC01C;
    public const ushort ReadAncConfig = 0xC01D;
    public const ushort ReadAnc = 0xC01E;
    public const ushort ReadEqPreset = 0xC01F;
    public const ushort ReadPersonalizedAnc = 0xC020;
    public const ushort ReadMimiEnable = 0xC022;
    public const ushort ReadSoundProfileId = 0xC024;
    public const ushort ReadDualEnable = 0xC027;
    public const ushort ReadDualList = 0xC028;
    public const ushort ReadLatency = 0xC041;
    public const ushort ReadFirmware = 0xC042;
    public const ushort ReadCustomEq = 0xC044;
    public const ushort ReadAdvancedEqStatus = 0xC04C;
    public const ushort ReadAdvancedEqBands = 0xC04D;
    public const ushort ReadEnhancedBass = 0xC04E;
    public const ushort ReadSpatialAudio = 0xC04F;
    public const ushort ReadListeningMode = 0xC050;
    public const ushort ReadAudiodoProfileOn = 0xC05A;
    public const ushort ReadSuperMicEnable = 0xC05E;
    public const ushort ReadCallTransparency = 0xC05F;
    public const ushort ReadWalkieTalkieMode = 0xC060;
    public const ushort ReadMicMode = 0xC064;
    public const ushort ReadLongPowerMode = 0xC067;
    public const ushort ReadFlatEq = 0xC068;
    public const ushort ReadThirdDriverEqMode = 0xC06C;
    public const ushort ReadThirdDriverEqValue = 0xC06D;
    public const ushort ReadAntiLeakageMode = 0xC071;

    // --- Write commands (0xF0xx -> ack 0x70xx) ---
    public const ushort SetRingBuds = 0xF002;
    public const ushort SetInEar = 0xF004;
    public const ushort SetUtcTime = 0xF00A;
    public const ushort SetLedCaseColor = 0xF00D;
    public const ushort SetAnc = 0xF00F;
    public const ushort SetEqPreset = 0xF010;
    public const ushort SetPersonalizedAnc = 0xF011;
    public const ushort SetMimiEnable = 0xF015;
    public const ushort SetDualEnable = 0xF01A;
    public const ushort SetDualConnect = 0xF01B;
    public const ushort SetListeningMode = 0xF01D;
    public const ushort SetLatency = 0xF040;
    public const ushort SetCustomEq = 0xF041;
    public const ushort SetAdvancedEqEnabled = 0xF04F;
    public const ushort SetAdvancedEqBands = 0xF050;
    public const ushort SetEnhancedBass = 0xF051;
    public const ushort SetSpatialAudio = 0xF052;
    public const ushort SetAudiodoProfileOn = 0xF05C;
    public const ushort SetSuperMicEnable = 0xF05F;
    public const ushort SetCallTransparency = 0xF060;
    public const ushort SetWalkieTalkieMode = 0xF061;
    public const ushort SetMicMode = 0xF065;
    public const ushort SetLongPowerMode = 0xF068;
    public const ushort SetThirdDriverEqMode = 0xF06C;
    public const ushort SetThirdDriverEqValue = 0xF06D;
    public const ushort SetScenarioMode = 0xF075;

    // --- Unsolicited pushes (0xE0xx) ---
    public const ushort PushBattery = 0xE001;
    public const ushort PushDeviceStatus = 0xE002;
    public const ushort PushAnc = 0xE003;
    public const ushort PushDualEnable = 0xE006;
    public const ushort PushDualDeviceEvent = 0xE00E;
    public const ushort PushAudiodoStatus = 0xE019;
    public const ushort PushFlatEq = 0xE01C;
    public const ushort PushAudiodoSpatial = 0xE029;

    public static bool IsSetCommand(ushort command) => (command & 0xFF00) == 0xF000;
    public static bool IsAckCommand(ushort command) => (command & 0xF000) == 0x7000;
    public static bool IsAckFor(ushort received, ushort requested)
        => (received & 0x8000) == 0 && (received & 0x7FFF) == (requested & 0x7FFF);
}
