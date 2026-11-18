namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// The metrics the layout engine needs from one font face. All values are in em (multiply by the font size in
/// points to get points).
/// </summary>
internal interface IFontMetrics
{
    /// <summary>A display name for error messages, e.g. "Helvetica-Bold" or "Lato (Lato-Bold.ttf)".</summary>
    string DisplayName { get; }

    /// <summary>Distance from the baseline to the top of the line box (positive).</summary>
    double Ascent { get; }

    /// <summary>Distance from the baseline to the bottom of the line box (negative).</summary>
    double Descent { get; }

    /// <summary>Extra space between lines.</summary>
    double LineGap { get; }

    bool CanRender(char character);

    /// <summary>The advance width of <paramref name="character"/>; throws when the face has no glyph for it.</summary>
    double GetAdvanceWidth(char character);
}

internal static class FontMetricsExtensions
{
    public static double MeasureWidth(this IFontMetrics metrics, ReadOnlySpan<char> text, double fontSize)
    {
        var width = 0d;
        foreach (var character in text)
        {
            width += metrics.GetAdvanceWidth(character);
        }

        return width * fontSize;
    }

    public static double LineHeight(this IFontMetrics metrics, double fontSize)
    {
        return (metrics.Ascent - metrics.Descent + metrics.LineGap) * fontSize;
    }
}
