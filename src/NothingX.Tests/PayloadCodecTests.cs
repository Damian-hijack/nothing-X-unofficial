using NothingX.Core.Devices;
using NothingX.Core.Protocol;
using Xunit;

namespace NothingX.Tests;

public class PayloadCodecTests
{
    [Fact]
    public void DecodesLiveB187ModelBatteryFirmwareAncAndLatency()
    {
        Assert.Equal("B187", PayloadCodec.DecodeModelId([0x87, 0xB1]));
        Assert.Equal("B184", PayloadCodec.DecodeModelId([0x84, 0xB1]));
        Assert.Equal("B172", PayloadCodec.DecodeModelId([0x72, 0xB1]));

        var bat = PayloadCodec.DecodeBattery([0x03, 0x02, 0x64, 0x03, 0x64, 0x04, 0x14]);
        Assert.Equal(100, bat.Left.Level);
        Assert.Equal(100, bat.Right.Level);
        Assert.Equal(20, bat.Case.Level);
        Assert.False(bat.Case.IsCharging);
        Assert.Null(bat.SingleBudInCaseHint);

        // Single bud connected -> closed case hint
        var single = PayloadCodec.DecodeBattery([0x01, 0x02, 0x5A]);
        Assert.NotNull(single.SingleBudInCaseHint);

        // Over-ear headphone battery (0x06) with charging bit
        var hp = PayloadCodec.DecodeBattery([0x01, 0x06, 0xD0]); // 0x80 | 80
        Assert.True(hp.Stereo.Connected);
        Assert.Equal(80, hp.Stereo.Level);
        Assert.True(hp.Stereo.IsCharging);

        Assert.Equal("1.0.1.74", PayloadCodec.DecodeFirmwareVersion("1.0.1.74"u8));

        // 6-byte B187 ANC payload -> Off
        var ancB187 = PayloadCodec.DecodeAnc([0x02, 0x01, 0x00, 0x01, 0x05, 0x00]);
        Assert.Equal((AncMode.Off, AncStrength.High), ancB187);

        // 3-byte Ear (2) ANC payload -> Transparency / Adaptive
        Assert.Equal((AncMode.Transparency, AncStrength.High), PayloadCodec.DecodeAnc([0x01, 0x07, 0x00]));
        Assert.Equal((AncMode.NoiseCancellation, AncStrength.Adaptive), PayloadCodec.DecodeAnc([0x01, 0x04, 0x00]));

        Assert.False(PayloadCodec.DecodeLatency([0x02]));
        Assert.True(PayloadCodec.DecodeLatency([0x01]));
    }

    [Fact]
    public void DecodesLive61ByteB187GestureAndSmartDialTable()
    {
        // Real 0x4018 payload from CMF Buds Pro 2 (B187) in BudsLink#31
        var payload = Convert.FromHexString(
            "0F020102090201030802010716020109010301020203010309030107160301090104010102040102090409020104010301040903010401071604010A17");

        var entries = PayloadCodec.DecodeGestures(payload);
        Assert.Equal(15, entries.Count);
        Assert.Equal("Left Earbud", entries[0].DeviceLabel);
        Assert.Equal("Skip Forward", entries[0].ActionLabel);
        Assert.Equal("Case Smart Dial", entries[^1].DeviceLabel);
        Assert.Equal("Rotate Dial", entries[^1].GestureLabel);
        Assert.Equal("Volume Control", entries[^1].ActionLabel);
    }

    [Fact]
    public void DecodesLive29ByteInEarCapabilityTable()
    {
        var payload = Convert.FromHexString("0E010102000301070109010A000B000C010E010F011201150116011801");
        var table = PayloadCodec.DecodeCapabilityTable(payload);
        Assert.Equal(14, table.Count);
        Assert.True(PayloadCodec.DecodeInEarFromTable(payload));
    }

    [Fact]
    public void RoundTripsCustomEqAndAdvancedParametricEq()
    {
        byte[] custom = PayloadCodec.EncodeCustomEq(3.5f, -1.0f, 2.5f, CustomEqSpec.DefaultTws);
        Assert.Equal(1 + 4 + (3 * 16), custom.Length);
        var decoded = PayloadCodec.DecodeCustomEq(custom);
        Assert.NotNull(decoded);
        Assert.Equal(3.5f, decoded.Value.Bass, 2);
        Assert.Equal(-1.0f, decoded.Value.Mid, 2);
        Assert.Equal(2.5f, decoded.Value.Treble, 2);

        var bands = new List<EqBand>
        {
            new(EqBand.Peak, 2.0f, 60f, 1.0f),
            new(EqBand.Peak, -1.5f, 1000f, 1.2f),
            new(EqBand.Peak, 4.0f, 8000f, 0.9f)
        };
        byte[] adv = PayloadCodec.EncodeAdvancedEqBands(bands);
        var parsed = PayloadCodec.DecodeAdvancedEqBands(adv);
        Assert.Equal(3, parsed.Count);
        Assert.Equal(4.0f, parsed[2].GainDb, 2);
        Assert.Equal(8000f, parsed[2].FrequencyHz, 1);
    }

    [Fact]
    public void EncodesBassSpatialRingAndTimeSync()
    {
        Assert.Equal([0x01, 0x06], PayloadCodec.EncodeEnhancedBass(true, 3));
        Assert.Equal((true, 5, (byte)0x12), PayloadCodec.DecodeEnhancedBass([0x01, 0x12]));
        Assert.Equal([0x01, 0x0A], PayloadCodec.EncodeEnhancedBass(true, 3, threeStage: true));

        Assert.Equal([0x01, 0x01], PayloadCodec.EncodeSpatialAudio(SpatialAudioMode.HeadTracked));
        Assert.Equal(SpatialAudioMode.Fixed, PayloadCodec.DecodeSpatialAudio([0x01, 0x00]));

        var hp = DeviceCatalog.FindById("headphone_1");
        Assert.Equal([0x06, 0x01], PayloadCodec.EncodeRingBuds(hp, true));
        var ear1 = DeviceCatalog.FindById("ear_1");
        Assert.Equal([0x01], PayloadCodec.EncodeRingBuds(ear1, true));
        var ear2 = DeviceCatalog.FindById("ear_2");
        Assert.Equal([0x02, 0x01], PayloadCodec.EncodeRingBuds(ear2, true, isLeft: true));
        Assert.Equal([0x03, 0x00], PayloadCodec.EncodeRingBuds(ear2, false, isLeft: false));

        var findTws = PayloadCodec.DecodeFindState([0x02, 0x02, 0x01, 0x03, 0x00]);
        Assert.Equal((true, false, (bool?)null), findTws);
        var findHp = PayloadCodec.DecodeFindState([0x01, 0x06, 0x01]);
        Assert.Equal(((bool?)null, (bool?)null, true), findHp);
        Assert.Null(PayloadCodec.DecodeFindState([]));
        Assert.Null(PayloadCodec.DecodeFindState([0x02, 0x02, 0x01]));

        byte[] ts = PayloadCodec.EncodeUtcTime(DateTimeOffset.FromUnixTimeSeconds(0x6A08B7D0));
        Assert.Equal([0x6A, 0x08, 0xB7, 0xD0], ts);
    }

    [Fact]
    public void DecodesDualEnableDualListAndDualEvents()
    {
        Assert.True(PayloadCodec.DecodeDualEnable([0x01]));
        Assert.False(PayloadCodec.DecodeDualEnable([0x00]));
        Assert.False(PayloadCodec.DecodeDualEnable([0x02]));
        Assert.Null(PayloadCodec.DecodeDualEnable([]));
        Assert.Null(PayloadCodec.DecodeDualEnable([0xFF]));

        // Real 0x4028 format: [reserved(2), count(1), flags(1), mac(6), lenByte(1), utf8Name...]
        byte[] name1 = "My PC"u8.ToArray();
        byte[] name2 = "Phone"u8.ToArray();
        byte[] payload =
        [
            0x00, 0x00, 0x02,
            0x11, 0x4A, 0x12, 0x8F, 0x33, 0x90, 0x01, (byte)name1.Length, .. name1,
            0x00, 0x9C, 0x54, 0x2B, 0xA0, 0x17, 0xC4, (byte)(0x80 | name2.Length), .. name2
        ];

        var (devices, reportedCount) = PayloadCodec.DecodeDualListPage(payload);
        Assert.Equal(2, reportedCount);
        Assert.Equal(2, devices.Count);

        Assert.Equal("4A:12:8F:33:90:01", devices[0].MacAddress);
        Assert.Equal("My PC", devices[0].Name);
        Assert.True(devices[0].IsConnected);
        Assert.True(devices[0].IsCurrentHost);

        Assert.Equal("9C:54:2B:A0:17:C4", devices[1].MacAddress);
        Assert.Equal("Phone…", devices[1].Name);
        Assert.False(devices[1].IsConnected);
        Assert.False(devices[1].IsCurrentHost);

        // 0xE00E event: [isConnected, mac(6), needUpdate]
        var evt = PayloadCodec.DecodeDualDeviceEvent([0x01, 0x9C, 0x54, 0x2B, 0xA0, 0x17, 0xC4, 0x00]);
        Assert.NotNull(evt);
        Assert.True(evt.Value.IsConnected);
        Assert.Equal("9C:54:2B:A0:17:C4", evt.Value.MacAddress);
        Assert.False(evt.Value.NeedUpdate);

        var evtRefresh = PayloadCodec.DecodeDualDeviceEvent([0x00, 0x9C, 0x54, 0x2B, 0xA0, 0x17, 0xC4, 0x01]);
        Assert.NotNull(evtRefresh);
        Assert.False(evtRefresh.Value.IsConnected);
        Assert.True(evtRefresh.Value.NeedUpdate);

        Assert.Equal([0x01, 0x9C, 0x54, 0x2B, 0xA0, 0x17, 0xC4], PayloadCodec.EncodeDualConnect(true, "9C-54-2B-A0-17-C4"));
        Assert.Throws<ArgumentException>(() => PayloadCodec.EncodeDualConnect(true, "invalid"));
    }
}
