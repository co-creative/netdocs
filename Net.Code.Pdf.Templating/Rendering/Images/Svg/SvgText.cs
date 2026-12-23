using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering.Images.Svg;

/// <summary>The document's fonts for the text of an SVG image (<see cref="DocumentResources"/>).</summary>
internal interface ISvgFonts
{
    /// <summary>
    /// The pieces of <paramref name="text"/> by the face each is set in: the first declared family that
    /// <paramref name="families"/> (a <c>font-family</c> list) names, else the body font, in the given bold and
    /// italic, with <c>theme.fallbackFonts</c> for the characters it lacks.
    /// </summary>
    IReadOnlyList<(IFontMetrics Face, string Text)> Faces(string? families, bool bold, bool italic, string text);
}

/// <summary>Writes SVG text with the PDF painter's fonts, so its glyphs are in the document's subsets.</summary>
internal interface ISvgFontWriter
{
    /// <summary>The resource name and the font object of a face.</summary>
    (string Name, PdfReference Reference) Use(IFontMetrics face);

    /// <summary>Shows <paramref name="text"/> in <paramref name="face"/> (the font set with <see cref="Use"/>).</summary>
    void Show(PdfContentBuilder content, IFontMetrics face, string text);
}

/// <summary>A piece of an SVG text in one face, placed in the text element's user space (y down, at the baseline).</summary>
internal sealed record SvgTextRun(IFontMetrics Face, string Text, double X, double Y, double Width, double FontSize);

/// <summary>The text of an SVG <c>text</c> element: its characters, as SVG collapses them, and its runs.</summary>
internal static class SvgText
{
    // Text properties this library doesn't draw: anything but their initial value fails on a <text>.
    private static readonly (string Name, string[] Initial)[] Unsupported =
    [
        ("letter-spacing", ["normal", "0"]),
        ("word-spacing", ["normal", "0"]),
        ("text-decoration", ["none"]),
        ("writing-mode", ["horizontal-tb", "lr-tb", "lr"]),
        ("textLength", []),
        ("lengthAdjust", []),
        ("rotate", []),
    ];

    /// <summary>
    /// Collapses whitespace as SVG does by default (<c>xml:space="default"</c>): line breaks are removed, tabs become
    /// spaces, runs of spaces one, and the ends are trimmed.
    /// </summary>
    public static string Collapse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var character = c is '\t' ? ' ' : c;
            if (character is '\n' or '\r' || (character == ' ' && (result.Length == 0 || result[^1] == ' ')))
            {
                continue;
            }

            result.Append(character);
        }

        return result.ToString().TrimEnd(' ');
    }

    /// <summary>Fails on what a <c>text</c> element may hold or set that isn't drawn.</summary>
    public static void Check(SvgElement text, SvgStyle style)
    {
        if (text.Children.Count > 0)
        {
            throw new SvgException($"<{text.Children[0].Name}> inside <text> isn't supported; a <text> element holds characters only", text.Children[0].Line);
        }

        if (style.FontError is { } error)
        {
            throw error;
        }

        foreach (var (name, initial) in Unsupported)
        {
            if (text[name] is { } value && !initial.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                throw new SvgException($"{name}=\"{value}\" on <text> isn't supported", text.Line);
            }
        }

        if (style.Fill.Kind == SvgPaintKind.Gradient || style.Stroke.Kind == SvgPaintKind.Gradient)
        {
            throw new SvgException("a gradient on <text> isn't supported; use a colour", text.Line);
        }
    }

    /// <summary>One value of <c>x</c>, <c>y</c>, <c>dx</c> or <c>dy</c>; a list (a position per character) fails.</summary>
    public static double Coordinate(SvgElement text, string name, double fontSize, double percentBase)
    {
        if (text[name] is not { } value)
        {
            return 0;
        }

        var parts = value.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1)
        {
            throw new SvgException($"{name}=\"{value}\" on <text> has several values; only one position per <text> is supported", text.Line);
        }

        return parts.Length == 0 ? 0 : SvgNumbers.FontLength(parts[0], name, text.Line, fontSize, percentBase);
    }

    /// <summary>
    /// The runs of a text: its pieces by face, placed after <c>text-anchor</c> (the whole width) and
    /// <c>dominant-baseline</c> (the first face's ascent and descent).
    /// </summary>
    public static IReadOnlyList<SvgTextRun> Layout(SvgElement element, string text, SvgStyle style, double x, double y, ISvgFonts fonts)
    {
        var size = style.FontSize;
        try
        {
            var pieces = fonts.Faces(style.FontFamily, style.Bold, style.Italic, text);
            var widths = pieces.Select(piece => piece.Face.MeasureWidth(piece.Text, size)).ToArray();
            var first = pieces[0].Face;
            var baseline = style.Baseline switch
            {
                "hanging" => first.Ascent * size,
                "middle" or "central" => (first.Ascent + first.Descent) / 2 * size,
                _ => 0,
            };

            var runs = new List<SvgTextRun>(pieces.Count);
            var left = x - (style.Anchor * widths.Sum());
            for (var i = 0; i < pieces.Count; i++)
            {
                runs.Add(new SvgTextRun(pieces[i].Face, pieces[i].Text, left, y + baseline, widths[i], size));
                left += widths[i];
            }

            return runs;
        }
        catch (MissingGlyphException ex)
        {
            var shown = text.Length <= 40 ? text : text[..40] + "…";
            throw new SvgException($"<text>{shown}</text>: {ex.Message}", element.Line);
        }
    }
}
