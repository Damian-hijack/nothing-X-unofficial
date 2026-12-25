namespace NothingX.Core.Protocol;

public readonly record struct EarFrame(
    byte Flags,
    ushort Command,
    byte Sequence,
    byte[] Payload,
    bool UsedPayloadOnlyCrc = false)
{
    public bool HasCrc => (Flags & NothingCommands.CrcFlagMask) != 0;
    public ushort CanonicalCommand => (ushort)(Command | 0x8000);

    public string ToHexSummary()
        => $"cmd=0x{Command:X4} seq={Sequence} len={Payload.Length} flags=0x{Flags:X2} data=[{Convert.ToHexString(Payload)}]";
}

/// <summary>
/// Encodes outgoing Nothing SPP frames and reassembles fragmented incoming RFCOMM byte streams.
///
/// Key interoperability fix verified against live hardware captures (CMF Buds Pro 2 B187
/// in maniacx/BudsLink#31 vs. Nothing Ear (2) B155 in Zyrecx/noctalia-plugins):
/// - Outgoing frames always use header 0x55 0x60 0x01 and full-frame CRC-16/ARC.
/// - Incoming frames may use flags 0x60 (CRC), 0x20 (push with CRC), or 0x00 (push without CRC).
/// - Firmware revisions differ on whether incoming CRC-16/ARC covers header+payload or payload-only;
///   this reassembler accepts either valid CRC-16/ARC while rejecting corrupted frames.
/// </summary>
public sealed class FrameCodec
{
    private readonly List<byte> _buffer = new(512);
    private byte _nextSequence;

    public int BufferedBytes => _buffer.Count;
    public int DroppedFrames { get; private set; }
    public int CrcMismatchCount { get; private set; }
    public int PayloadOnlyCrcFrames { get; private set; }

    public byte NextSequence()
    {
        _nextSequence = _nextSequence >= 250 ? (byte)1 : (byte)(_nextSequence + 1);
        return _nextSequence;
    }

    public static byte[] Encode(ushort command, byte sequence, ReadOnlySpan<byte> payload, bool payloadOnlyCrc = false)
    {
        if (payload.Length > NothingCommands.MaxPayloadLength)
        {
            throw new ArgumentOutOfRangeException(nameof(payload), $"Payload exceeds max length {NothingCommands.MaxPayloadLength}.");
        }

        int totalLen = NothingCommands.HeaderLength + payload.Length + NothingCommands.CrcLength;
        byte[] frame = new byte[totalLen];

        frame[0] = NothingCommands.SyncByte;
        frame[1] = NothingCommands.DefaultFlags;
        frame[2] = NothingCommands.ProtocolVersion;
        frame[3] = (byte)(command & 0xFF);
        frame[4] = (byte)((command >> 8) & 0xFF);
        frame[5] = (byte)(payload.Length & 0xFF);
        frame[6] = (byte)((payload.Length >> 8) & 0xFF);
        frame[7] = sequence;

        if (payload.Length > 0)
        {
            payload.CopyTo(frame.AsSpan(NothingCommands.HeaderLength));
        }

        ReadOnlySpan<byte> crcRegion = payloadOnlyCrc
            ? frame.AsSpan(NothingCommands.HeaderLength, payload.Length)
            : frame.AsSpan(0, NothingCommands.HeaderLength + payload.Length);

        ushort crc = Crc16Arc.Compute(crcRegion);
        frame[totalLen - 2] = (byte)(crc & 0xFF);
        frame[totalLen - 1] = (byte)((crc >> 8) & 0xFF);
        return frame;
    }

    public static byte[] EncodeNoCrcPush(ushort command, byte sequence, ReadOnlySpan<byte> payload)
    {
        int totalLen = NothingCommands.HeaderLength + payload.Length;
        byte[] frame = new byte[totalLen];
        frame[0] = NothingCommands.SyncByte;
        frame[1] = NothingCommands.PushNoCrcFlags;
        frame[2] = NothingCommands.ProtocolVersion;
        frame[3] = (byte)(command & 0xFF);
        frame[4] = (byte)((command >> 8) & 0xFF);
        frame[5] = (byte)(payload.Length & 0xFF);
        frame[6] = (byte)((payload.Length >> 8) & 0xFF);
        frame[7] = sequence;
        payload.CopyTo(frame.AsSpan(NothingCommands.HeaderLength));
        return frame;
    }

    public void Reset()
    {
        _buffer.Clear();
    }

    /// <summary>Feeds arbitrary stream bytes and yields every complete, valid frame.</summary>
    public List<EarFrame> Feed(ReadOnlySpan<byte> chunk)
    {
        var frames = new List<EarFrame>();
        if (chunk.Length == 0)
        {
            return frames;
        }

        foreach (byte b in chunk)
        {
            _buffer.Add(b);
        }

        int offset = 0;
        while (offset < _buffer.Count)
        {
            if (_buffer[offset] != NothingCommands.SyncByte)
            {
                offset++;
                continue;
            }

            if (_buffer.Count - offset < NothingCommands.HeaderLength)
            {
                break;
            }

            byte flags = _buffer[offset + 1];
            byte version = _buffer[offset + 2];

            // Known Nothing headers use version 0x01 and flags in {0x00, 0x20, 0x60}
            if (version != NothingCommands.ProtocolVersion || (flags & 0x9F) != 0)
            {
                offset++;
                DroppedFrames++;
                continue;
            }

            int payloadLength = _buffer[offset + 5] | (_buffer[offset + 6] << 8);
            if (payloadLength > NothingCommands.MaxPayloadLength)
            {
                offset++;
                DroppedFrames++;
                continue;
            }

            int crcLen = (flags & NothingCommands.CrcFlagMask) != 0 ? NothingCommands.CrcLength : 0;
            int totalLength = NothingCommands.HeaderLength + payloadLength + crcLen;
            if (_buffer.Count - offset < totalLength)
            {
                break;
            }

            byte[] raw = _buffer.GetRange(offset, totalLength).ToArray();
            bool usedPayloadOnlyCrc = false;

            if (crcLen > 0)
            {
                ushort receivedCrc = (ushort)(raw[totalLength - 2] | (raw[totalLength - 1] << 8));
                ushort fullCrc = Crc16Arc.Compute(raw.AsSpan(0, totalLength - 2));
                if (fullCrc != receivedCrc)
                {
                    ushort payloadCrc = Crc16Arc.Compute(raw.AsSpan(NothingCommands.HeaderLength, payloadLength));
                    if (payloadCrc == receivedCrc)
                    {
                        usedPayloadOnlyCrc = true;
                        PayloadOnlyCrcFrames++;
                    }
                    else
                    {
                        CrcMismatchCount++;
                        offset++;
                        continue;
                    }
                }
            }

            ushort command = (ushort)(raw[3] | (raw[4] << 8));
            byte sequence = raw[7];
            byte[] payload = payloadLength == 0
                ? []
                : raw.AsSpan(NothingCommands.HeaderLength, payloadLength).ToArray();

            frames.Add(new EarFrame(flags, command, sequence, payload, usedPayloadOnlyCrc));
            offset += totalLength;
        }

        if (offset > 0)
        {
            _buffer.RemoveRange(0, offset);
        }

        return frames;
    }
}
