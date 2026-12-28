using Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// Metrics of a PDF standard font from Adobe's font metrics (<see cref="Standard14Metrics"/>). The line box uses
/// the font bounding box, which gives line heights close to the matching TrueType fonts (Helvetica 1.156 em, Arial
/// 1.15 em).
/// </summary>
internal sealed class StandardFontMetrics : IFontMetrics
{
    private const double Thousand = 1000d;

    /// <param name="font">The font.</param>
    /// <param name="kerned">Whether <see cref="Shape"/> kerns with Adobe's pairs (<c>theme.kernStandardFonts</c>).</param>
    public StandardFontMetrics(StandardFont font, bool kerned = false)
    {
        Font = font;
        Kerned = kerned;
        Data = Standard14Metrics.Get(font);
        DisplayName = Data.PostScriptName;
        Ascent = Data.FontBBox[3] / Thousand;
        Descent = Data.FontBBox[1] / Thousand;
    }

    public StandardFont Font { get; }

    /// <summary>Whether <see cref="Shape"/> kerns.</summary>
    public bool Kerned { get; }

    public Standard14FontData Data { get; }

    public string DisplayName { get; }

    public double Ascent { get; }

    public double Descent { get; }

    public double LineGap => 0;

    public bool CanRender(int codePoint) => TryGetCode(codePoint, out var code) && Data.TryGetWidth(code, out _);

    public double GetAdvanceWidth(int codePoint)
    {
        if (!TryGetCode(codePoint, out var code) || !Data.TryGetWidth(code, out var width))
        {
            // Validation rejects such characters unless the document has fallback fonts; then none of them has it.
            throw new MissingGlyphException(DisplayName, codePoint);
        }

        return width / Thousand;
    }

    /// <summary>One glyph per character, with Adobe's pair kerning when it was asked for.</summary>
    public void Shape(ReadOnlySpan<char> text, List<ShapedGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        var pairs = Kerned ? Standard14Kerning.Get(Font) : default;
        var start = 0;
        byte previous = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var advance = GetAdvanceWidth(rune.Value);
            if (!pairs.IsEmpty)
            {
                TryGetCode(rune.Value, out var code);
                if (previous != 0 && Standard14Kerning.Find(pairs, previous, code) is var kerning and not 0)
                {
                    glyphs[^1] = glyphs[^1] with { Kerning = kerning / Thousand };
                }

                previous = code;
            }

            glyphs.Add(new ShapedGlyph(0, start, rune.Utf16SequenceLength, advance, 0));
            start += rune.Utf16SequenceLength;
        }
    }

    // The text is written with WinAnsiEncoding (PdfStandardFont), so the widths are looked up by WinAnsi code.
    private bool TryGetCode(int codePoint, out byte code)
    {
        code = 0;
        return Data.Encoding == Standard14Encoding.WinAnsi && WinAnsiEncoding.TryEncode(codePoint, out code);
    }
}
