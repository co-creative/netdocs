using System.Buffers;
using System.Globalization;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>Number formatting for PDF: invariant culture, no exponent, a fixed maximum precision.</summary>
internal static class PdfNumber
{
    /// <summary>Reals are rounded to this many decimals (1/100000 pt is far below any device resolution).</summary>
    public const int MaxDecimals = 5;

    // The largest double has 309 digits; nearly every number is much shorter.
    private const int UsualLength = 32;
    private const int MaximumLength = 400;

    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(double value)
    {
        var output = new ArrayBufferWriter<byte>(UsualLength);
        Write(output, value);
        return Encoding.ASCII.GetString(output.WrittenSpan);
    }

    /// <summary>Writes a number straight into <paramref name="output"/>: a page has thousands, too many for a string each.</summary>
    public static void Write(IBufferWriter<byte> output, long value)
    {
        value.TryFormat(output.GetSpan(UsualLength), out var length, default, CultureInfo.InvariantCulture);
        output.Advance(length);
    }

    /// <summary>As <see cref="Write(IBufferWriter{byte}, long)"/>, rounded to <see cref="MaxDecimals"/>.</summary>
    public static void Write(IBufferWriter<byte> output, double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A PDF number must be finite.");
        }

        var rounded = Math.Round(value, MaxDecimals, MidpointRounding.AwayFromZero);
        if (rounded == 0)
        {
            output.Write("0"u8);
            return;
        }

        if (!rounded.TryFormat(output.GetSpan(UsualLength), out var length, "0.#####", CultureInfo.InvariantCulture))
        {
            rounded.TryFormat(output.GetSpan(MaximumLength), out length, "0.#####", CultureInfo.InvariantCulture);
        }

        output.Advance(length);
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

    /// <summary>Two-byte codes, such as glyph ids, as a hexadecimal string.</summary>
    public static void WriteHexString(IBufferWriter<byte> output, ReadOnlySpan<ushort> codes)
    {
        output.Write("<"u8);
        foreach (var code in codes)
        {
            WriteHex(output, code);
        }

        output.Write(">"u8);
    }

    /// <summary>Four hexadecimal digits.</summary>
    public static void WriteHex(IBufferWriter<byte> output, ushort value)
    {
        var digits = output.GetSpan(4);
        for (var i = 0; i < 4; i++)
        {
            digits[i] = HexDigit((value >> (12 - (4 * i))) & 0xF);
        }

        output.Advance(4);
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
