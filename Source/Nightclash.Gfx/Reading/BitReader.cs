namespace Nightclash.Gfx.Reading;

/// <summary>
/// Reads numbers that take any number of bits, as shapes have them.
/// </summary>
internal sealed class BitReader
{
    private readonly byte[] data;
    private int position; // in bits

    public BitReader(byte[] data)
    {
        this.data = data;
    }

    /// <summary>
    /// The next number. The first bit is the largest one.
    /// </summary>
    public int GetNumber(int bits)
    {
        int value = 0;
        for (int index = 0; index < bits; index++)
        {
            value = value << 1 | data[position / 8] >> (7 - position % 8) & 1;
            position++;
        }
        return value;
    }

    /// <summary>
    /// The next number, which can be negative.
    /// </summary>
    public int GetSigned(int bits)
    {
        int value = GetNumber(bits);
        return bits > 0 && value >> (bits - 1) != 0 ? value - (1 << bits) : value;
    }

    /// <summary>
    /// The next yes or no.
    /// </summary>
    public bool GetFlag()
    {
        return GetNumber(1) != 0;
    }

    /// <summary>
    /// The next whole byte.
    /// </summary>
    public int GetByte()
    {
        SkipToByte();
        return GetNumber(8);
    }

    /// <summary>
    /// The next two bytes, the small one first.
    /// </summary>
    public int GetShort()
    {
        return GetByte() | GetByte() << 8;
    }

    /// <summary>
    /// Leaves the rest of a byte that was only read in part.
    /// </summary>
    public void SkipToByte()
    {
        position = (position + 7) / 8 * 8;
    }
}
