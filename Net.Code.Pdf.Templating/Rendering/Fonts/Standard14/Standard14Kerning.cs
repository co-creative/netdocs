namespace Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;

/// <summary>
/// The kerning pairs of Helvetica and Times from Adobe's Core14 AFM data, for the characters of WinAnsiEncoding. A pair is
/// one number, and the pairs are in its order: the left code, the right code and the value (16 bits, in 1/1000 em).
/// </summary>
internal static partial class Standard14Kerning
{
    /// <summary>The change of the space between two characters by code, in 1/1000 em (negative: closer).</summary>
    public static short Find(ReadOnlySpan<uint> pairs, byte left, byte right)
    {
        var key = ((uint)left << 8) | right;
        int low = 0, high = pairs.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var pair = pairs[middle] >> 16;
            if (pair == key)
            {
                return unchecked((short)pairs[middle]);
            }

            if (pair < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return 0;
    }
}
