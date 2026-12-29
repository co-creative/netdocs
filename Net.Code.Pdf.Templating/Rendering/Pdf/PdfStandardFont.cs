using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>
/// One of the 14 standard fonts, referenced (not embedded) as a Type 1 font. The Latin fonts are written with
/// <c>/Encoding /WinAnsiEncoding</c> and text is encoded with <see cref="WinAnsiEncoding"/>; Symbol and ZapfDingbats
/// keep their built-in encoding. Same shape as <see cref="PdfType0Font"/>: allocate the reference up front, encode
/// text for the pages, write the dictionary once.
/// </summary>
internal sealed class PdfStandardFont
{
    private byte[] _codes = [];
    private bool _written;

    public PdfStandardFont(StandardFont font, PdfReference reference)
    {
        Font = font;
        Data = Standard14Metrics.Get(font);
        Reference = reference ?? throw new ArgumentNullException(nameof(reference));
    }

    public StandardFont Font { get; }

    public Standard14FontData Data { get; }

    public PdfReference Reference { get; }

    /// <summary>The WinAnsi codes for <paramref name="text"/>; throws for a character the font cannot show. Valid until the next call.</summary>
    public ReadOnlySpan<byte> Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Data.Encoding != Standard14Encoding.WinAnsi)
        {
            throw new NotSupportedException($"{Data.PostScriptName} has a built-in encoding; text is not encoded to it.");
        }

        if (_codes.Length < text.Length)
        {
            _codes = new byte[text.Length * 2];
        }

        var count = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (!WinAnsiEncoding.TryEncode(rune.Value, out var code) || !Data.TryGetWidth(code, out _))
            {
                throw new InvalidOperationException(
                    $"The standard font {Data.PostScriptName} cannot write {FontMetricsExtensions.DescribeCodePoint(rune.Value)}.");
            }

            _codes[count++] = code;
        }

        return _codes.AsSpan(0, count);
    }

    public void Write(PdfWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_written)
        {
            throw new InvalidOperationException("The font has already been written.");
        }

        _written = true;
        var dictionary = new PdfDictionary
        {
            ["Type"] = PdfName.Of("Font"),
            ["Subtype"] = PdfName.Of("Type1"),
            ["BaseFont"] = PdfName.Of(Data.PostScriptName),
        };
        if (Data.Encoding == Standard14Encoding.WinAnsi)
        {
            dictionary["Encoding"] = PdfName.Of("WinAnsiEncoding");
        }

        writer.Write(Reference, dictionary);
    }
}
