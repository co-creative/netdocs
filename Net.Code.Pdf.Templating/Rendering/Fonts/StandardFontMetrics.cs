using UglyToad.PdfPig.Fonts.AdobeFontMetrics;
using UglyToad.PdfPig.Fonts.Encodings;
using UglyToad.PdfPig.Fonts.Standard14Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// Metrics of a PDF standard font from its Adobe font metrics. The line box uses the font bounding box, which
/// gives line heights close to the matching TrueType fonts (Helvetica 1.156 em, Arial 1.15 em).
/// </summary>
internal sealed class StandardFontMetrics : IFontMetrics
{
    private const double Thousand = 1000d;
    private readonly AdobeFontMetrics _metrics;

    public StandardFontMetrics(Standard14Font font)
    {
        Font = font;
        _metrics = Standard14.GetAdobeFontMetrics(font);
        DisplayName = _metrics.FontName;
        Ascent = _metrics.BoundingBox.Top / Thousand;
        Descent = _metrics.BoundingBox.Bottom / Thousand;
    }

    public Standard14Font Font { get; }

    public string DisplayName { get; }

    public double Ascent { get; }

    public double Descent { get; }

    public double LineGap => 0;

    public bool CanRender(int codePoint)
    {
        return codePoint is >= ' ' and <= '~' && FontRegistry.IsStandardFontCharacter((char)codePoint) &&
            _metrics.CharacterMetrics.ContainsKey(GlyphName((char)codePoint));
    }

    public double GetAdvanceWidth(int codePoint)
    {
        if (!CanRender(codePoint) || !_metrics.CharacterMetrics.TryGetValue(GlyphName((char)codePoint), out var metric))
        {
            throw new InvalidOperationException(
                $"The standard font {DisplayName} cannot write {FontMetricsExtensions.DescribeCodePoint(codePoint)}; declare a " +
                "TrueType font in the fonts section and use it as theme.fontName.");
        }

        return metric.Width.X / Thousand;
    }

    // PdfPig writes standard fonts with StandardEncoding: the byte written for an ASCII character is its code, and
    // the glyph shown is the StandardEncoding name for that code (e.g. 0x27 is quoteright).
    private static string GlyphName(char character) => StandardEncoding.Instance.GetName(character);
}
