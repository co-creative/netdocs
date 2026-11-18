using System.Security.Cryptography;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Replaces the random file identifier PdfPig writes in the trailer (<c>/ID [&lt;hex&gt;&lt;hex&gt;]</c>) with one
/// derived from the content: the first 16 bytes of a SHA-256 over the file with the identifier digits zeroed.
/// A file with incremental updates (attachments) has one trailer per section, linked by <c>/Prev</c>; every trailer
/// gets the same identifier. The identifier keeps its length, so the cross-reference offsets stay valid.
/// </summary>
internal static class DeterministicPdfId
{
    private const int HexDigits = 32;

    public static void Apply(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        var digits = FindIdentifierDigits(pdf);
        foreach (var start in digits)
        {
            pdf.AsSpan(start, HexDigits).Fill((byte)'0');
        }

        var hash = SHA256.HashData(pdf);
        var hex = Encoding.ASCII.GetBytes(Convert.ToHexString(hash, 0, HexDigits / 2));

        foreach (var start in digits)
        {
            hex.CopyTo(pdf.AsSpan(start, HexDigits));
        }
    }

    /// <summary>The start of both identifier strings of every trailer, from the last trailer back along /Prev.</summary>
    private static List<int> FindIdentifierDigits(byte[] pdf)
    {
        var span = pdf.AsSpan();
        var digits = new List<int>();
        var trailer = span.LastIndexOf("trailer"u8);
        if (trailer < 0)
        {
            throw new InvalidOperationException("The PDF writer produced no trailer.");
        }

        var visited = new HashSet<int>();
        while (visited.Add(trailer))
        {
            var end = span[trailer..].IndexOf("startxref"u8);
            var dictionary = end < 0 ? span[trailer..] : span.Slice(trailer, end);

            var idKey = dictionary.IndexOf("/ID"u8);
            if (idKey < 0)
            {
                throw new InvalidOperationException("The PDF writer produced no /ID in the trailer.");
            }

            var position = trailer + idKey + 3;
            position = Skip(span, position, " \r\n"u8);
            Expect(span, position++, (byte)'[');
            position = Skip(span, position, " \r\n"u8);
            digits.Add(ReadHexString(span, ref position));
            position = Skip(span, position, " \r\n"u8);
            digits.Add(ReadHexString(span, ref position));

            if (ReadPrev(dictionary) is not { } previous)
            {
                break;
            }

            // The previous section's trailer follows its cross-reference table, which holds only digits and keywords.
            var next = previous < span.Length ? span[(int)previous..].IndexOf("trailer"u8) : -1;
            if (next < 0)
            {
                throw new InvalidOperationException("The PDF has a /Prev that points to no cross-reference section.");
            }

            trailer = (int)previous + next;
        }

        return digits;
    }

    private static long? ReadPrev(ReadOnlySpan<byte> dictionary)
    {
        var key = dictionary.IndexOf("/Prev"u8);
        if (key < 0)
        {
            return null;
        }

        var position = Skip(dictionary, key + 5, " \r\n"u8);
        long value = 0;
        var count = 0;
        while (position < dictionary.Length && char.IsAsciiDigit((char)dictionary[position]))
        {
            value = (value * 10) + (dictionary[position] - '0');
            position++;
            count++;
        }

        return count == 0 ? throw new InvalidOperationException("The PDF has an invalid /Prev.") : value;
    }

    private static int ReadHexString(ReadOnlySpan<byte> span, ref int position)
    {
        Expect(span, position, (byte)'<');
        var start = position + 1;
        var end = start + HexDigits;
        if (end >= span.Length || span[end] != (byte)'>' || !IsHex(span[start..end]))
        {
            throw new InvalidOperationException("The PDF writer produced an unexpected /ID format.");
        }

        position = end + 1;
        return start;
    }

    private static bool IsHex(ReadOnlySpan<byte> digits)
    {
        foreach (var digit in digits)
        {
            if (!char.IsAsciiHexDigit((char)digit))
            {
                return false;
            }
        }

        return true;
    }

    private static int Skip(ReadOnlySpan<byte> span, int position, ReadOnlySpan<byte> characters)
    {
        while (position < span.Length && characters.Contains(span[position]))
        {
            position++;
        }

        return position;
    }

    private static void Expect(ReadOnlySpan<byte> span, int position, byte expected)
    {
        if (position >= span.Length || span[position] != expected)
        {
            throw new InvalidOperationException("The PDF writer produced an unexpected /ID format.");
        }
    }
}
