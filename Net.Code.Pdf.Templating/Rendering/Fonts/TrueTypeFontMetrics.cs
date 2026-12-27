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

    public double GetAdvanceWidth(int codePoint)
    {
        var glyph = Font.GetGlyphId(codePoint);
        if (glyph == 0 || ComplexScripts.NameOf(codePoint) is not null)
        {
            throw new MissingGlyphException(DisplayName, codePoint);
        }

        return Font.GetAdvanceWidth(glyph) / _unitsPerEm;
    }

    public double GetKerning(int leftCodePoint, int rightCodePoint) => Font.GetKerning(leftCodePoint, rightCodePoint) / _unitsPerEm;
}
