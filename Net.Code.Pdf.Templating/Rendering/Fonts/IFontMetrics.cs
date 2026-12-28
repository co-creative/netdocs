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

    /// <summary>
    /// Turns text into glyphs, added to <paramref name="glyphs"/> in the order they are drawn. Measuring, line breaking and
    /// the PDF all take the glyphs from here, so they can't disagree. Throws when the face has no glyph for a character.
    /// A face without rules of its own gives one glyph per character, without kerning.
    /// </summary>
    void Shape(ReadOnlySpan<char> text, List<ShapedGlyph> glyphs)
    {
        var start = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            glyphs.Add(new ShapedGlyph(0, start, rune.Utf16SequenceLength, GetAdvanceWidth(rune.Value), 0));
            start += rune.Utf16SequenceLength;
        }
    }
}

internal static class FontMetricsExtensions
{
    // Measuring is by far the most frequent use of shaping, so it reuses one list per thread.
    [ThreadStatic]
    private static List<ShapedGlyph>? _measured;

    public static double MeasureWidth(this IFontMetrics metrics, ReadOnlySpan<char> text, double fontSize)
    {
        var glyphs = _measured ??= [];
        glyphs.Clear();
        metrics.Shape(text, glyphs);

        var width = 0d;
        var kerning = 0d;
        foreach (var glyph in glyphs)
        {
            width += glyph.Advance;
            width += kerning;
            kerning = glyph.Kerning;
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
