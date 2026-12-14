using System.Buffers;
using System.Globalization;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>Number formatting for PDF: invariant culture, no exponent, a fixed maximum precision.</summary>
internal static class PdfNumber
{
    /// <summary>Reals are rounded to this many decimals (1/100000 pt is far below any device resolution).</summary>
    public const int MaxDecimals = 5;

    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A PDF number must be finite.");
        }

        var rounded = Math.Round(value, MaxDecimals, MidpointRounding.AwayFromZero);
        if (rounded == 0)
        {
            return "0";
        }

        return rounded.ToString("0.#####", CultureInfo.InvariantCulture);
    }
}

/// <summary>Lexical helpers shared by objects and content streams.</summary>
internal static class PdfSyntax
{
    public static bool IsDelimiter(byte value)
    {
        return value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or
            (byte)'}' or (byte)'/' or (byte)'%';
    }

    public static byte HexDigit(int value) => (byte)"0123456789ABCDEF"[value];

    public static void WriteLiteralString(IBufferWriter<byte> output, ReadOnlySpan<byte> bytes)
    {
        var span = output.GetSpan((bytes.Length * 2) + 2);
        var length = 0;
        span[length++] = (byte)'(';
        foreach (var b in bytes)
        {
            switch (b)
            {
                case (byte)'(' or (byte)')' or (byte)'\\':
                    span[length++] = (byte)'\\';
                    span[length++] = b;
                    break;
                case (byte)'\r':
                    span[length++] = (byte)'\\';
                    span[length++] = (byte)'r';
                    break;
                case (byte)'\n':
                    span[length++] = (byte)'\\';
                    span[length++] = (byte)'n';
                    break;
                default:
                    span[length++] = b;
                    break;
            }
        }

        span[length++] = (byte)')';
        output.Advance(length);
    }

    public static void WriteHexString(IBufferWriter<byte> output, ReadOnlySpan<byte> bytes)
    {
        var span = output.GetSpan((bytes.Length * 2) + 2);
        var length = 0;
        span[length++] = (byte)'<';
        foreach (var b in bytes)
        {
            span[length++] = HexDigit(b >> 4);
            span[length++] = HexDigit(b & 0xF);
        }

        span[length++] = (byte)'>';
        output.Advance(length);
    }
}
