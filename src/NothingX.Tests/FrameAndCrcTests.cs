using NothingX.Core.Protocol;
using Xunit;

namespace NothingX.Tests;

public class FrameAndCrcTests
{
    [Theory]
    // Outgoing frames (full-frame CRC-16/ARC) captured from live BudsLink#31 session
    [InlineData("5560011CC0000001C8DD", 0xC01C, 1, false)]
    [InlineData("55600107C0000002ECDE", 0xC007, 2, false)]
    [InlineData("5560011FC00000030D1C", 0xC01F, 3, false)]
    [InlineData("55600142C0000004A113", 0xC042, 4, false)]
    [InlineData("5560010AF00400056A08B7D01558", 0xF00A, 5, false)]
    // Incoming frames (payload-only CRC-16/ARC) captured from live CMF Buds Pro 2 (B187)
    [InlineData("5560011C4002000187B1A234", 0x401C, 1, true)]
    [InlineData("5560010740070002030264036404141B7E", 0x4007, 2, true)]
    [InlineData("5560011F4001000300BF40", 0x401F, 3, true)]
    [InlineData("5560014240080004312E302E312E3734D835", 0x4042, 4, true)]
    [InlineData("5560010A70000005FFFF", 0x700A, 5, true)]
    [InlineData("5560014E4002000B0112802D", 0x404E, 11, true)]
    [InlineData("5560014F4001000C00BF40", 0x404F, 12, true)]
    [InlineData("5560011E4006000A0201000105006EA9", 0x401E, 10, true)]
    [InlineData("5560011D40000009FFFF", 0x401D, 9, true)]
    [InlineData("5560014140010007023E81", 0x4041, 7, true)]
    public void ParsesAllLiveCapturedHardwareFrames(string hex, ushort expectedCmd, byte expectedSeq, bool expectedPayloadOnlyCrc)
    {
        var codec = new FrameCodec();
        var frames = codec.Feed(Convert.FromHexString(hex));

        var frame = Assert.Single(frames);
        Assert.Equal(expectedCmd, frame.Command);
        Assert.Equal(expectedSeq, frame.Sequence);
        Assert.Equal(expectedPayloadOnlyCrc, frame.UsedPayloadOnlyCrc);
        Assert.Equal(0, codec.CrcMismatchCount);
    }

    [Fact]
    public void ParsesNoCrcPushFrameFromB187()
    {
        var codec = new FrameCodec();
        var push = Convert.FromHexString("5500010EE008000001DB9ECFDB707C01");
        var frames = codec.Feed(push);

        var frame = Assert.Single(frames);
        Assert.Equal(NothingCommands.PushDualDeviceEvent, frame.Command);
        Assert.False(frame.HasCrc);
        Assert.Equal(8, frame.Payload.Length);
    }

    [Fact]
    public void KnownEarctlCrc16VectorMatches()
    {
        byte[] bytes = [0x55, 0x60, 0x01, 0x34, 0x12, 0x02, 0x00, 0x01, 0xAA, 0xBB];
        Assert.Equal((ushort)0xFA6A, Crc16Arc.Compute(bytes));
    }

    [Fact]
    public void ReassemblesSplitAndCoalescedFramesWithGarbagePrefix()
    {
        var f1 = FrameCodec.Encode(NothingCommands.ReadBattery, 1, [0x01, 0x02]);
        var f2 = FrameCodec.Encode(NothingCommands.ReadFirmware, 2, [0x31, 0x2E, 0x30]);
        byte[] stream = [0xDE, 0xAD, .. f1, .. f2];

        var codec = new FrameCodec();
        var received = new List<EarFrame>();
        // Feed 3 bytes at a time to simulate arbitrary RFCOMM segmentation
        for (int i = 0; i < stream.Length; i += 3)
        {
            int count = Math.Min(3, stream.Length - i);
            received.AddRange(codec.Feed(stream.AsSpan(i, count)));
        }

        Assert.Equal(2, received.Count);
        Assert.Equal(NothingCommands.ReadBattery, received[0].Command);
        Assert.Equal(NothingCommands.ReadFirmware, received[1].Command);
        Assert.Equal(0, codec.BufferedBytes);
    }

    [Fact]
    public void RejectsCorruptedCrcFrames()
    {
        byte[] frame = FrameCodec.Encode(NothingCommands.ReadAnc, 1, [0x01, 0x05, 0x00]);
        frame[^1] ^= 0xFF;

        var codec = new FrameCodec();
        var parsed = codec.Feed(frame);
        Assert.Empty(parsed);
        Assert.Equal(1, codec.CrcMismatchCount);
    }
}
