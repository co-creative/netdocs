using System.Security.Cryptography;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Replaces the random file identifier PdfPig writes in the trailer (<c>/ID [&lt;hex&gt;&lt;hex&gt;]</c>) with one
/// derived from the content: the first 16 bytes of a SHA-256 over the file with the identifier digits zeroed.
/// The identifier keeps its length, so the cross-reference offsets stay valid.
/// </summary>
internal static class DeterministicPdfId
{
    private const int HexDigits = 32;

    public static void Apply(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        var (first, second) = FindIdentifierDigits(pdf);

        pdf.AsSpan(first, HexDigits).Fill((byte)'0');
        pdf.AsSpan(second, HexDigits).Fill((byte)'0');

        var hash = SHA256.HashData(pdf);
        var hex = Encoding.ASCII.GetBytes(Convert.ToHexString(hash, 0, HexDigits / 2));

        hex.CopyTo(pdf.AsSpan(first, HexDigits));
        hex.CopyTo(pdf.AsSpan(second, HexDigits));
    }

    private static (int First, int Second) FindIdentifierDigits(byte[] pdf)
    {
        var span = pdf.AsSpan();
        var trailer = span.LastIndexOf("trailer"u8);
        var idKey = trailer < 0 ? -1 : span[trailer..].IndexOf("/ID"u8);
        if (idKey < 0)
        {
            throw new InvalidOperationException("The PDF writer produced no /ID in the trailer.");
        }

        var position = trailer + idKey + 3;
        position = Skip(span, position, " \r\n"u8);
        Expect(span, position++, (byte)'[');
        position = Skip(span, position, " \r\n"u8);
        var first = ReadHexString(span, ref position);
        position = Skip(span, position, " \r\n"u8);
        var second = ReadHexString(span, ref position);
        return (first, second);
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
