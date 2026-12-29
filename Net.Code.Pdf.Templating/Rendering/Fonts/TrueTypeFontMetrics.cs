using System.Text;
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
        : this(Parse(fontBytes, displayName), displayName)
    {
    }

    public TrueTypeFontMetrics(TrueTypeFile font, string displayName)
    {
        ArgumentNullException.ThrowIfNull(font);

        Font = font;
        DisplayName = displayName;
        _unitsPerEm = Font.UnitsPerEm;
        Ascent = Font.Ascender / _unitsPerEm;
        Descent = Font.Descender / _unitsPerEm;
        LineGap = Font.LineGap / _unitsPerEm;
    }

    // The same face with its ligatures.
    private TrueTypeFontMetrics(TrueTypeFontMetrics face)
    {
        Font = face.Font;
        DisplayName = face.DisplayName;
        _unitsPerEm = face._unitsPerEm;
        Ascent = face.Ascent;
        Descent = face.Descent;
        LineGap = face.LineGap;
        Ligatures = face.Font.Ligatures;
    }

    /// <summary>Parses a font file; the error for a damaged one names the font.</summary>
    public static TrueTypeFile Parse(byte[] fontBytes, string displayName)
    {
        ArgumentNullException.ThrowIfNull(fontBytes);

        try
        {
            return TrueTypeFile.Parse(fontBytes);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidOperationException($"Font {displayName} is not a readable TrueType font: {ex.Message}", ex);
        }
    }

    /// <summary>The ligatures text is set with; null for none.</summary>
    public Ligatures? Ligatures { get; }

    /// <summary>This face (the same <see cref="Font"/>) with its ligatures, or itself when the font has none.</summary>
    public TrueTypeFontMetrics WithLigatures() => Font.Ligatures.Lookups.Count == 0 ? this : new TrueTypeFontMetrics(this);

    /// <summary>The parsed font, for embedding.</summary>
    public TrueTypeFile Font { get; }

    public string DisplayName { get; }

    public double Ascent { get; }

    public double Descent { get; }

    public double LineGap { get; }

    public bool CanRender(int codePoint) => ComplexScripts.NameOf(codePoint) is null && Font.GetGlyphId(codePoint) != 0;

    public double GetAdvanceWidth(int codePoint) => Font.GetAdvanceWidth(GlyphOf(codePoint)) / _unitsPerEm;

    /// <summary>One glyph per character or ligature, with the font's pair kerning.</summary>
    public void Shape(ReadOnlySpan<char> text, List<ShapedGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        if (Ligatures is not null)
        {
            ShapeWithLigatures(Ligatures, text, glyphs);
            return;
        }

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

    private void ShapeWithLigatures(Ligatures ligatures, ReadOnlySpan<char> text, List<ShapedGlyph> result)
    {
        var glyphs = new List<ShapedGlyph>(text.Length);
        var start = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = GlyphOf(rune.Value);
            glyphs.Add(new ShapedGlyph(glyph, start, rune.Utf16SequenceLength, Advance(glyph), 0));
            start += rune.Utf16SequenceLength;
        }

        ligatures.Apply(text, glyphs, Advance);

        // The kerning is between what is drawn: a ligature has pairs of its own.
        for (var i = 0; i < glyphs.Count; i++)
        {
            var glyph = glyphs[i];
            if (i < glyphs.Count - 1)
            {
                Rune.DecodeLastFromUtf16(text.Slice(glyph.Start, glyph.Length), out var left, out _);
                Rune.DecodeFromUtf16(text[glyphs[i + 1].Start..], out var right, out _);
                glyph = glyph with { Kerning = Font.GetKerning(glyph.Id, glyphs[i + 1].Id, left.Value, right.Value) / _unitsPerEm };
            }

            result.Add(glyph);
        }
    }

    private double Advance(ushort glyph) => Font.GetAdvanceWidth(glyph) / _unitsPerEm;

    private ushort GlyphOf(int codePoint)
    {
        var glyph = Font.GetGlyphId(codePoint);
        return glyph == 0 || ComplexScripts.NameOf(codePoint) is not null
            ? throw new MissingGlyphException(DisplayName, codePoint)
            : glyph;
    }
}
