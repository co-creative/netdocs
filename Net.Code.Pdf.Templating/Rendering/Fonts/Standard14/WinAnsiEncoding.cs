namespace Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;

/// <summary>
/// WinAnsiEncoding (ISO 32000-1, Annex D.2; Windows code page 1252): printable ASCII, Latin-1 from 0xA0 and the
/// typographic characters in 0x80–0x9F (€, ‚, ƒ, „, …, †, ‡, ˆ, ‰, Š, ‹, Œ, Ž, ‘, ’, “, ”, •, –, —, ˜, ™, š, ›,
/// œ, ž, Ÿ). Control codes and 0x7F, 0x81, 0x8D, 0x8F, 0x90 and 0x9D are not part of it.
/// </summary>
internal static class WinAnsiEncoding
{
    private static readonly int[] HighCodes =
    [
        0x20AC, -1, 0x201A, 0x0192, 0x201E, 0x2026, 0x2020, 0x2021, 0x02C6, 0x2030, 0x0160, 0x2039, 0x0152, -1, 0x017D, -1,
        -1, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2013, 0x2014, 0x02DC, 0x2122, 0x0161, 0x203A, 0x0153, -1, 0x017E, 0x0178
    ];

    private static readonly Dictionary<int, byte> CodeByCodePoint = BuildReverse();

    /// <summary>The code point a code stands for, or -1 when the code is not part of the encoding.</summary>
    public static int ToCodePoint(byte code)
    {
        return code switch
        {
            >= 0x20 and <= 0x7E => code,
            >= 0x80 and <= 0x9F => HighCodes[code - 0x80],
            >= 0xA0 => code,
            _ => -1
        };
    }

    public static bool TryEncode(int codePoint, out byte code) => CodeByCodePoint.TryGetValue(codePoint, out code);

    public static bool CanEncode(int codePoint) => CodeByCodePoint.ContainsKey(codePoint);

    /// <summary>The codes for <paramref name="text"/>; throws for a character outside the encoding.</summary>
    public static byte[] Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var codes = new List<byte>(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (!TryEncode(rune.Value, out var code))
            {
                throw new InvalidOperationException(
                    $"WinAnsiEncoding has no code for {FontMetricsExtensions.DescribeCodePoint(rune.Value)}.");
            }

            codes.Add(code);
        }

        return [.. codes];
    }

    private static Dictionary<int, byte> BuildReverse()
    {
        var reverse = new Dictionary<int, byte>();
        for (var code = 0; code < 256; code++)
        {
            var codePoint = ToCodePoint((byte)code);
            if (codePoint >= 0)
            {
                reverse.Add(codePoint, (byte)code);
            }
        }

        return reverse;
    }
}
