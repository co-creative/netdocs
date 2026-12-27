using System.Text;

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

    /// <summary>Whether the face has a glyph for a Unicode code point (characters outside the BMP included).</summary>
    bool CanRender(int codePoint);

    /// <summary>The advance width of a Unicode code point; throws when the face has no glyph for it.</summary>
    double GetAdvanceWidth(int codePoint);

    /// <summary>The change of the space between two characters next to each other (negative: closer); 0 without kerning.</summary>
    double GetKerning(int leftCodePoint, int rightCodePoint) => 0;
}

internal static class FontMetricsExtensions
{
    public static double MeasureWidth(this IFontMetrics metrics, ReadOnlySpan<char> text, double fontSize)
    {
        var width = 0d;
        var previous = -1;
        foreach (var rune in text.EnumerateRunes())
        {
            width += metrics.GetAdvanceWidth(rune.Value);
            if (previous >= 0)
            {
                width += metrics.GetKerning(previous, rune.Value);
            }

            previous = rune.Value;
        }

        return width * fontSize;
    }

    /// <summary>A code point for error messages: <c>'é' (U+00E9)</c>.</summary>
    public static string DescribeCodePoint(int codePoint)
    {
        var text = Rune.IsValid(codePoint) ? new Rune(codePoint).ToString() : "?";
        return $"'{text}' (U+{codePoint:X4})";
    }

    public static double LineHeight(this IFontMetrics metrics, double fontSize)
    {
        return (metrics.Ascent - metrics.Descent + metrics.LineGap) * fontSize;
    }
}
