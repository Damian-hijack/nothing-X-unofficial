namespace NothingX.Core.Protocol;

/// <summary>
/// CRC-16/ARC (init 0xFFFF, reflected polynomial 0xA001, no final XOR).
/// Verified against real hardware captures from Nothing Ear (2), CMF Buds Pro 2,
/// and the community ear-web / earctl / BudsLink protocol specifications.
/// </summary>
public static class Crc16Arc
{
    private static readonly ushort[] LookupTable = BuildTable();

    private static ushort[] BuildTable()
    {
        var table = new ushort[256];
        for (int i = 0; i < 256; i++)
        {
            ushort crc = (ushort)i;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0
                    ? (ushort)((crc >> 1) ^ 0xA001)
                    : (ushort)(crc >> 1);
            }
            table[i] = crc;
        }
        return table;
    }

    public static ushort Compute(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (byte b in data)
        {
            crc = (ushort)((crc >> 8) ^ LookupTable[(crc ^ b) & 0xFF]);
        }
        return crc;
    }
}
