using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// Metrics of an embedded TrueType font, read with <see cref="TrueTypeFile"/>: ascent, descent and line gap from
/// hhea, advance widths from hmtx through the Unicode cmap.
/// </summary>
internal sealed class TrueTypeFontMetrics : IFontMetrics
{
    private readonly double _unitsPerEm;

    public TrueTypeFontMetrics(byte[] fontBytes, string displayName)
    {
        ArgumentNullException.ThrowIfNull(fontBytes);

        FontBytes = fontBytes;
        DisplayName = displayName;

        try
        {
            Font = TrueTypeFile.Parse(fontBytes);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidOperationException($"Font {displayName} is not a readable TrueType font: {ex.Message}", ex);
        }

        _unitsPerEm = Font.UnitsPerEm;
        Ascent = Font.Ascender / _unitsPerEm;
        Descent = Font.Descender / _unitsPerEm;
        LineGap = Font.LineGap / _unitsPerEm;
    }

    public byte[] FontBytes { get; }

    /// <summary>The parsed font, for embedding.</summary>
    public TrueTypeFile Font { get; }

    public string DisplayName { get; }

    public double Ascent { get; }

    public double Descent { get; }

    public double LineGap { get; }

    public bool CanRender(int codePoint) => ComplexScripts.NameOf(codePoint) is null && Font.GetGlyphId(codePoint) != 0;

    public double GetAdvanceWidth(int codePoint) => Font.GetAdvanceWidth(GlyphOf(codePoint)) / _unitsPerEm;

    /// <summary>One glyph per character, with the font's pair kerning.</summary>
    public void Shape(ReadOnlySpan<char> text, List<ShapedGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        var start = 0;
        ushort previous = 0;
        var previousCodePoint = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = GlyphOf(rune.Value);
            if (previous != 0 && Font.GetKerning(previous, glyph, previousCodePoint, rune.Value) is var kerning and not 0)
            {
                glyphs[^1] = glyphs[^1] with { Kerning = kerning / _unitsPerEm };
            }

            glyphs.Add(new ShapedGlyph(glyph, start, rune.Utf16SequenceLength, Font.GetAdvanceWidth(glyph) / _unitsPerEm, 0));
            start += rune.Utf16SequenceLength;
            previous = glyph;
            previousCodePoint = rune.Value;
        }
    }

    private ushort GlyphOf(int codePoint)
    {
        var glyph = Font.GetGlyphId(codePoint);
        return glyph == 0 || ComplexScripts.NameOf(codePoint) is not null
            ? throw new MissingGlyphException(DisplayName, codePoint)
            : glyph;
    }
}
