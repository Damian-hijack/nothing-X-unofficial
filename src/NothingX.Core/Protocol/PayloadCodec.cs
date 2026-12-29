using System.Buffers.Binary;
using System.Text;

namespace NothingX.Core.Protocol;

/// <summary>
/// Clean-room binary payload encoders and decoders for the Nothing / CMF SPP protocol.
/// Handles real-world firmware quirks (3-byte and 6-byte ANC payloads, empty unsupported
/// replies, LE model IDs, SH/13/MA/M3 serial numbers, B187 61-byte gesture+SmartDial
/// tables, and IEEE-754 LE float32 EQ bands).
/// </summary>
public static class PayloadCodec
{
    public const byte BatteryLeftId = 0x02;
    public const byte BatteryRightId = 0x03;
    public const byte BatteryCaseId = 0x04;
    public const byte BatteryStereoId = 0x06;
    public const byte BatteryLevelMask = 0x7F;
    public const byte BatteryChargingMask = 0x80;

    // ANC wire bytes
    public const byte AncHighByte = 0x01;
    public const byte AncMidByte = 0x02;
    public const byte AncLowByte = 0x03;
    public const byte AncAdaptiveByte = 0x04;
    public const byte AncOffByte = 0x05;
    public const byte AncTransparencyByte = 0x07;

    // --- Decoders ---

    public static BatteryState DecodeBattery(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1)
        {
            return BatteryState.Empty;
        }

        int count = payload[0];
        var left = BatteryUnit.Disconnected;
        var right = BatteryUnit.Disconnected;
        var @case = BatteryUnit.Disconnected;
        var stereo = BatteryUnit.Disconnected;

        for (int i = 0; i < count; i++)
        {
            int idx = 1 + (i * 2);
            if (idx + 1 >= payload.Length)
            {
                break;
            }

            byte id = payload[idx];
            byte status = payload[idx + 1];
            int level = Math.Clamp(status & BatteryLevelMask, 0, 100);
            bool charging = (status & BatteryChargingMask) != 0;
            var unit = new BatteryUnit(level, charging, true);

            switch (id)
            {
                case BatteryLeftId: left = unit; break;
                case BatteryRightId: right = unit; break;
                case BatteryCaseId: @case = unit; break;
                case BatteryStereoId: stereo = unit; break;
            }
        }

        return new BatteryState(left, right, @case, stereo);
    }

    /// <summary>
    /// Decodes 0x401C model ID payload: 2 bytes LE, e.g. [0x87, 0xB1] -> "B187",
    /// [0x72, 0xB1] -> "B172", [0x84, 0xB1] -> "B184".
    /// </summary>
    public static string? DecodeModelId(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2)
        {
            return null;
        }

        byte low = payload[0];
        byte high = payload[1];
        if (low == 0 && high == 0)
        {
            return null;
        }

        // Observed wire format: high nibble 'B' (0xB1 -> "B1"), low byte BCD/hex (0x72 -> "72").
        return $"B{high & 0x0F}{low:X2}";
    }

    /// <summary>
    /// Decodes 0x4006 response: 7 bytes of framing followed by comma-separated k,type,val lines.
    /// Line with type == "4" contains the device serial number.
    /// </summary>
    public static string? DecodeSerialNumber(ReadOnlySpan<byte> payload)
    {
        if (payload.Length <= 7)
        {
            return null;
        }

        string text = Encoding.ASCII.GetString(payload[7..]).Trim('\0', ' ', '\r', '\n');
        // Handle both newline-separated and concatenated records.
        foreach (string line in text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = line.Split(',');
            if (parts.Length >= 3 && parts[1].Trim() == "4")
            {
                string sn = parts[2].Trim();
                if (!string.IsNullOrEmpty(sn))
                {
                    return sn;
                }
            }
        }

        return null;
    }

    public static string DecodeFirmwareVersion(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty)
        {
            return string.Empty;
        }
        return Encoding.ASCII.GetString(payload).Trim('\0', ' ');
    }

    /// <summary>
    /// Decodes 0x401E / 0xE003 ANC payload.
    /// Supports both:
    /// - 3-byte Ear (2) / classic format: [0x01, modeByte, 0x00]
    /// - 6-byte CMF Buds Pro 2 (B187) format: [0x02, 0x01, 0x00, 0x01, modeByte, 0x00]
    /// </summary>
    public static (AncMode Mode, AncStrength Strength)? DecodeAnc(ReadOnlySpan<byte> payload)
    {
        byte modeByte;
        if (payload.Length >= 5 && payload[0] == 0x02)
        {
            modeByte = payload[4];
        }
        else if (payload.Length >= 2)
        {
            modeByte = payload[1];
        }
        else if (payload.Length == 1)
        {
            modeByte = payload[0];
        }
        else
        {
            return null;
        }

        return modeByte switch
        {
            AncHighByte => (AncMode.NoiseCancellation, AncStrength.High),
            AncMidByte => (AncMode.NoiseCancellation, AncStrength.Mid),
            AncLowByte => (AncMode.NoiseCancellation, AncStrength.Low),
            AncAdaptiveByte => (AncMode.NoiseCancellation, AncStrength.Adaptive),
            AncOffByte => (AncMode.Off, AncStrength.High),
            AncTransparencyByte => (AncMode.Transparency, AncStrength.High),
            _ => null
        };
    }

    public static byte[] EncodeAnc(AncMode mode, AncStrength strength)
    {
        byte modeByte = mode switch
        {
            AncMode.Off => AncOffByte,
            AncMode.Transparency => AncTransparencyByte,
            AncMode.NoiseCancellation => strength switch
            {
                AncStrength.High => AncHighByte,
                AncStrength.Mid => AncMidByte,
                AncStrength.Low => AncLowByte,
                AncStrength.Adaptive => AncAdaptiveByte,
                _ => AncHighByte
            },
            _ => AncOffByte
        };

        return [0x01, modeByte, 0x00];
    }

    public static int? DecodeEqPreset(ReadOnlySpan<byte> payload)
        => payload.Length >= 1 ? payload[0] : null;

    public static byte[] EncodeEqPreset(int presetIndex)
        => [(byte)Math.Clamp(presetIndex, 0, 255), 0x00];

    public static bool? DecodeBooleanByte(ReadOnlySpan<byte> payload)
        => payload.Length >= 1 ? payload[0] == 0x01 : null;

    public static bool? DecodeLatency(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1)
        {
            return null;
        }
        return payload[0] == 0x01;
    }

    public static byte[] EncodeLatency(bool enabled)
        => [enabled ? (byte)0x01 : (byte)0x02, 0x00];

    public static byte[] EncodeInEarSetting(bool enabled)
        => [0x01, 0x01, enabled ? (byte)0x01 : (byte)0x00];

    /// <summary>
    /// Decodes 0x400E capability/in-ear table observed on B155 (19B) and B187 (29B):
    /// [count, (featureId, value)...]. Note that live wear state is NOT exposed here;
    /// this represents the device setting/capability table.
    /// </summary>
    public static Dictionary<byte, byte> DecodeCapabilityTable(ReadOnlySpan<byte> payload)
    {
        var map = new Dictionary<byte, byte>();
        if (payload.Length < 1)
        {
            return map;
        }

        int count = payload[0];
        for (int i = 0; i < count; i++)
        {
            int idx = 1 + (i * 2);
            if (idx + 1 >= payload.Length)
            {
                break;
            }
            map[payload[idx]] = payload[idx + 1];
        }
        return map;
    }

    public static bool? DecodeInEarFromTable(ReadOnlySpan<byte> payload)
    {
        var table = DecodeCapabilityTable(payload);
        // Feature ID 0x01 tracks the in-ear detection toggle on B155/B187.
        return table.TryGetValue(0x01, out byte val) ? val != 0 : (payload.Length >= 3 ? payload[2] != 0 : null);
    }

    public static (bool Enabled, int Level, byte RawLevel)? DecodeEnhancedBass(ReadOnlySpan<byte> payload, bool threeStage = false)
    {
        if (payload.Length < 2)
        {
            return null;
        }
        bool enabled = payload[0] == 0x01;
        byte raw = payload[1];
        int level;
        if (threeStage)
        {
            level = raw switch
            {
                <= 2 => 1,
                <= 6 => 2,
                _ => 3
            };
        }
        else
        {
            // Standard models encode level * 2 (2..10); B187 has been observed reporting 0x12 (18).
            level = raw > 10 ? 5 : Math.Clamp((raw + 1) / 2, 1, 5);
        }
        return (enabled, level, raw);
    }

    public static byte[] EncodeEnhancedBass(bool enabled, int level, bool threeStage = false)
    {
        byte wireLevel;
        if (!enabled)
        {
            wireLevel = 0;
        }
        else if (threeStage)
        {
            wireLevel = Math.Clamp(level, 1, 3) switch
            {
                1 => 2,
                2 => 6,
                _ => 10
            };
        }
        else
        {
            wireLevel = (byte)(Math.Clamp(level, 1, 5) * 2);
        }
        return [enabled ? (byte)0x01 : (byte)0x00, wireLevel];
    }

    public static SpatialAudioMode DecodeSpatialAudio(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1)
        {
            return SpatialAudioMode.Off;
        }
        byte mode = payload[0];
        byte head = payload.Length > 1 ? payload[1] : (byte)0;
        if (head == 1)
        {
            return SpatialAudioMode.HeadTracked;
        }
        return mode == 1 ? SpatialAudioMode.Fixed : SpatialAudioMode.Off;
    }

    public static byte[] EncodeSpatialAudio(SpatialAudioMode mode) => mode switch
    {
        SpatialAudioMode.HeadTracked => [0x01, 0x01],
        SpatialAudioMode.Fixed => [0x01, 0x00],
        _ => [0x00, 0x00]
    };

    /// <summary>
    /// Encodes 3-band Custom EQ (0xF041): [count=3][totalGain f32 LE][3 x (type, gain, freq, Q)][3 x 3 pad bytes].
    /// Band order per ear-web wire format: PEAK (mid), HIGH_SHELF (treble), LOW_SHELF (bass).
    /// </summary>
    public static byte[] EncodeCustomEq(float bassDb, float midDb, float trebleDb, CustomEqSpec spec)
    {
        float bass = Math.Clamp(bassDb, -6f, 6f);
        float mid = Math.Clamp(midDb, -6f, 6f);
        float treble = Math.Clamp(trebleDb, -6f, 6f);

        var bands = new EqBand[]
        {
            new(EqBand.Peak, mid, spec.FreqPeak, spec.QPeak),
            new(EqBand.HighShelf, treble, spec.FreqHigh, spec.QHigh),
            new(EqBand.LowShelf, bass, spec.FreqLow, spec.QLow)
        };

        float maxGain = MathF.Max(0f, MathF.Max(mid, MathF.Max(treble, bass)));
        float totalGain = -maxGain;

        byte[] packet = new byte[1 + 4 + (bands.Length * 16)];
        int offset = 0;
        packet[offset++] = (byte)bands.Length;
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), totalGain);
        offset += 4;

        foreach (var b in bands)
        {
            packet[offset++] = b.FilterType;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), b.GainDb);
            offset += 4;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), b.FrequencyHz);
            offset += 4;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), b.QFactor);
            offset += 4;
        }
        // Remaining 3 * 3 bytes stay 0x00.
        return packet;
    }

    public static (float Bass, float Mid, float Treble)? DecodeCustomEq(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1 + 4 + (3 * 13))
        {
            return null;
        }
        int count = payload[0];
        if (count < 3)
        {
            return null;
        }

        int offset = 5;
        float mid = 0, treble = 0, bass = 0;
        for (int i = 0; i < count && offset + 13 <= payload.Length; i++)
        {
            byte filterType = payload[offset];
            float gain = BinaryPrimitives.ReadSingleLittleEndian(payload.Slice(offset + 1, 4));
            switch (filterType)
            {
                case EqBand.Peak: mid = gain; break;
                case EqBand.HighShelf: treble = gain; break;
                case EqBand.LowShelf: bass = gain; break;
            }
            offset += 13;
        }
        return (Math.Clamp(bass, -6f, 6f), Math.Clamp(mid, -6f, 6f), Math.Clamp(treble, -6f, 6f));
    }

    /// <summary>
    /// Encodes 8-band Advanced Parametric EQ (0xF050 / 0xF06D):
    /// [profileIndex=0][bandCount][totalGain f32 LE] + N x [filterType, gain, freq, Q].
    /// </summary>
    public static byte[] EncodeAdvancedEqBands(IReadOnlyList<EqBand> bands)
    {
        float maxGain = 0f;
        foreach (var b in bands)
        {
            if (b.GainDb > maxGain) maxGain = b.GainDb;
        }
        float totalGain = -maxGain;

        byte[] packet = new byte[2 + 4 + (bands.Count * 13)];
        int offset = 0;
        packet[offset++] = 0; // profileIndex
        packet[offset++] = (byte)bands.Count;
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), totalGain);
        offset += 4;

        foreach (var b in bands)
        {
            packet[offset++] = b.FilterType;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), Math.Clamp(b.GainDb, -12f, 12f));
            offset += 4;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), b.FrequencyHz);
            offset += 4;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, 4), b.QFactor);
            offset += 4;
        }
        return packet;
    }

    public static List<EqBand> DecodeAdvancedEqBands(ReadOnlySpan<byte> payload)
    {
        var result = new List<EqBand>();
        if (payload.Length < 6)
        {
            return result;
        }
        int count = payload[1];
        int offset = 6;
        for (int i = 0; i < count && offset + 13 <= payload.Length; i++)
        {
            byte filterType = payload[offset];
            float gain = BinaryPrimitives.ReadSingleLittleEndian(payload.Slice(offset + 1, 4));
            float freq = BinaryPrimitives.ReadSingleLittleEndian(payload.Slice(offset + 5, 4));
            float q = BinaryPrimitives.ReadSingleLittleEndian(payload.Slice(offset + 9, 4));
            result.Add(new EqBand(filterType, gain, freq, q));
            offset += 13;
        }
        return result;
    }

    public static string DecodeSoundProfileId(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty)
        {
            return string.Empty;
        }
        return Encoding.ASCII.GetString(payload).Trim('\0', ' ');
    }

    /// <summary>
    /// Decodes 0x4018 gesture / Smart Dial mapping table:
    /// [count, count x (deviceId, buttonId, gestureType, actionCode)].
    /// Verified against live 61-byte CMF Buds Pro 2 (B187) trace from maniacx/BudsLink#31.
    /// </summary>
    public static List<GestureEntry> DecodeGestures(ReadOnlySpan<byte> payload)
    {
        var entries = new List<GestureEntry>();
        if (payload.Length < 1)
        {
            return entries;
        }
        int count = payload[0];
        for (int i = 0; i < count; i++)
        {
            int idx = 1 + (i * 4);
            if (idx + 3 >= payload.Length)
            {
                break;
            }
            byte dev = payload[idx];
            byte btn = payload[idx + 1];
            byte gType = payload[idx + 2];
            byte action = payload[idx + 3];
            entries.Add(new GestureEntry(
                dev,
                btn,
                gType,
                action,
                GetDeviceSideLabel(dev),
                GetGestureTypeLabel(dev, btn, gType),
                GetActionLabel(action)));
        }
        return entries;
    }

    public static string GetDeviceSideLabel(byte deviceId) => deviceId switch
    {
        0x02 => "Left Earbud",
        0x03 => "Right Earbud",
        0x04 => "Case Smart Dial",
        0x06 => "Headphones",
        _ => $"Device 0x{deviceId:X2}"
    };

    public static string GetGestureTypeLabel(byte deviceId, byte buttonId, byte type)
    {
        if (deviceId == 0x04)
        {
            return (buttonId, type) switch
            {
                (0x01, 0x01) => "Single Press",
                (0x01, 0x02) => "Double Press",
                (0x01, 0x03) => "Triple Press",
                (0x01, 0x07) => "Press & Hold",
                (0x09, 0x02) => "Double Press (Dial Alt)",
                (0x09, 0x03) => "Triple Press (Dial Alt)",
                (0x01, 0x0A) => "Rotate Dial",
                _ => $"Dial Gesture ({buttonId:X2}/{type:X2})"
            };
        }

        return type switch
        {
            0x01 => "Single Pinch / Tap",
            0x02 => "Double Pinch / Tap",
            0x03 => "Triple Pinch / Tap",
            0x07 => "Pinch & Hold",
            0x09 => "Double Pinch & Hold",
            _ => $"Gesture 0x{type:X2}"
        };
    }

    public static string GetActionLabel(byte action) => action switch
    {
        0x01 => "No Action",
        0x02 => "Play / Pause",
        0x08 => "Skip Back",
        0x09 => "Skip Forward",
        0x0A or 0x14 or 0x15 or 0x16 => "Noise Control",
        0x0B => "Voice Assistant",
        0x11 => "Low Latency / Game Mode",
        0x12 => "Volume Up",
        0x13 => "Volume Down",
        0x17 => "Volume Control",
        _ => $"Action 0x{action:X2}"
    };

    public static byte[] EncodeRingBuds(DeviceProfile? profile, bool ring, bool isLeft = true)
    {
        string model = profile?.ModelCode ?? "";
        if (model == "B181")
        {
            return [ring ? (byte)0x01 : (byte)0x00];
        }
        if (profile?.FormFactor is FormFactor.OverEar or FormFactor.Neckband
            || model is "B170" or "B164" or "B175" or "B186" or "B192")
        {
            return [0x06, ring ? (byte)0x01 : (byte)0x00];
        }
        return [isLeft ? (byte)0x02 : (byte)0x03, ring ? (byte)0x01 : (byte)0x00];
    }

    /// <summary>
    /// Decodes 0x4002 find-device state payload: [count, count x (position, ringing)].
    /// position: 0x02 = left earbud, 0x03 = right earbud, 0x06 = single body (over-ear/neckband).
    /// </summary>
    public static (bool? Left, bool? Right, bool? Headphone)? DecodeFindState(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1)
        {
            return null;
        }
        int count = payload[0];
        if (payload.Length != 1 + (count * 2))
        {
            return null;
        }

        bool? left = null;
        bool? right = null;
        bool? headphone = null;
        for (int i = 0; i < count; i++)
        {
            int idx = 1 + (i * 2);
            byte pos = payload[idx];
            bool ringing = payload[idx + 1] == 0x01;
            switch (pos)
            {
                case 0x02: left = ringing; break;
                case 0x03: right = ringing; break;
                case 0x06: headphone = ringing; break;
            }
        }
        return (left, right, headphone);
    }

    public static byte[] EncodeUtcTime(DateTimeOffset utcNow)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)Math.Max(0, utcNow.ToUnixTimeSeconds()));
        return bytes;
    }

    public static bool? DecodeDualEnable(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1)
        {
            return null;
        }
        return payload[0] switch
        {
            0x01 => true,
            0x00 or 0x02 => false,
            _ => null
        };
    }

    public static byte[] EncodeDualConnect(bool connect, string macAddress)
    {
        string clean = macAddress.Replace(":", "").Replace("-", "").Trim();
        if (clean.Length != 12)
        {
            throw new ArgumentException($"Invalid Bluetooth MAC address: '{macAddress}'.", nameof(macAddress));
        }
        byte[] mac = Convert.FromHexString(clean);
        byte[] payload = new byte[1 + mac.Length];
        payload[0] = connect ? (byte)0x01 : (byte)0x00;
        mac.CopyTo(payload.AsSpan(1));
        return payload;
    }

    /// <summary>
    /// Decodes 0x4028 paginated multipoint host list matching radiance-project/ear-web
    /// and maniacx/BudsLink:
    /// [reserved(2), count(1), entries...], where each entry is:
    /// [flags(1), mac(6), lengthByte(1), utf8Name(length)].
    /// flags: high nibble (0xF0) non-zero => current host (isSelf);
    ///        low nibble (0x0F) non-zero => connected.
    /// lengthByte: bit 0x80 => clipped name (length 0x1F), else lengthByte &amp; 0x7F.
    /// </summary>
    public static (List<DualConnectedDevice> Devices, int ReportedCount) DecodeDualListPage(ReadOnlySpan<byte> payload)
    {
        var devices = new List<DualConnectedDevice>();
        if (payload.Length < 3)
        {
            return (devices, -1);
        }

        int count = payload[2];
        int offset = 3;
        for (int i = 0; i < count && offset + 8 <= payload.Length; i++)
        {
            byte flags = payload[offset];
            bool isSelf = (flags & 0xF0) != 0;
            bool connected = (flags & 0x0F) != 0;
            string mac = FormatMac(payload.Slice(offset + 1, 6));
            byte lengthByte = payload[offset + 7];
            bool clipped = (lengthByte & 0x80) != 0;
            int requestedLen = clipped ? 0x1F : (lengthByte & 0x7F);
            offset += 8;

            int available = payload.Length - offset;
            int nameLen = Math.Min(requestedLen, available);
            string name = nameLen > 0
                ? Encoding.UTF8.GetString(payload.Slice(offset, nameLen))
                    .Replace("\0", string.Empty)
                    .Replace("\uFFFD", string.Empty)
                    .Trim()
                : string.Empty;
            if (clipped && name.Length > 0)
            {
                name += "…";
            }

            offset += nameLen;
            devices.Add(new DualConnectedDevice(
                mac,
                string.IsNullOrWhiteSpace(name) ? mac : name,
                connected,
                isSelf));
        }

        return (devices, count);
    }

    public static List<DualConnectedDevice> DecodeDualList(ReadOnlySpan<byte> payload)
        => DecodeDualListPage(payload).Devices;

    /// <summary>
    /// Decodes unsolicited 0xE00E multipoint device event:
    /// [isConnected(1), mac(6), needUpdate(1, optional)].
    /// </summary>
    public static (bool IsConnected, string MacAddress, bool NeedUpdate)? DecodeDualDeviceEvent(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 7)
        {
            return null;
        }
        bool isConnected = payload[0] == 0x01;
        string mac = FormatMac(payload.Slice(1, 6));
        bool needUpdate = payload.Length >= 8 && payload[7] == 0x01;
        return (isConnected, mac, needUpdate);
    }

    private static string FormatMac(ReadOnlySpan<byte> bytes)
        => $"{bytes[0]:X2}:{bytes[1]:X2}:{bytes[2]:X2}:{bytes[3]:X2}:{bytes[4]:X2}:{bytes[5]:X2}";
}
