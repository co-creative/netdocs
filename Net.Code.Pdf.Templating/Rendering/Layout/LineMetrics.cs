using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The line height and ascent (points) of a text block: the largest over the faces its spans use, so a line
/// mixing faces never overlaps the next. Text in one face keeps that face's metrics.
/// </summary>
internal readonly record struct LineMetrics(double LineHeight, double Ascent)
{
    public static LineMetrics Of(TextBlock block, ILayoutResources resources) =>
        Of(block.Spans.Select(span => span.Style).Append(block.Style.Face), block.Style.FontSize, resources)
            .At(block.LineHeight, block.Style.FontSize);

    /// <summary>
    /// These metrics with a line height of <paramref name="factor"/> times the font size, the difference split
    /// above and below the text (half-leading); unchanged without a factor.
    /// </summary>
    public LineMetrics At(double? factor, double fontSize) =>
        factor is { } value ? new LineMetrics(value * fontSize, Ascent + (((value * fontSize) - LineHeight) / 2)) : this;

    public static LineMetrics Of(IEnumerable<FontStyle> faces, double fontSize, ILayoutResources resources)
    {
        // Every row of a table comes here, nearly always with one face.
        var height = double.NegativeInfinity;
        var ascent = double.NegativeInfinity;
        FontStyle? last = null;
        foreach (var face in faces)
        {
            if (face == last)
            {
                continue;
            }

            last = face;
            var font = resources.GetFont(face);
            height = Math.Max(height, font.LineHeight(fontSize));
            ascent = Math.Max(ascent, font.Ascent * fontSize);
        }

        return new LineMetrics(height, ascent);
    }
}
