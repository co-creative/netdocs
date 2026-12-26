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
internal sealed record SvgTextRun(IFontMetrics Face, string Text, double X, double Y, double Width, double FontSize)
{
    /// <summary>The style the run is drawn in: the text element's, or its <c>tspan</c>'s.</summary>
    public required SvgStyle Style { get; init; }

    /// <summary>The <c>tspan</c>s around the run, outermost first.</summary>
    public IReadOnlyList<SvgElement> Spans { get; init; } = [];
}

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
        ("baseline-shift", ["baseline", "0"]),
    ];

    // Fails on what a text or tspan element may hold or set that isn't drawn.
    private static void Check(SvgElement text, SvgStyle style)
    {
        if (text.Children.FirstOrDefault(child => child.Name is not ("tspan" or SvgElement.Characters)) is { } other)
        {
            throw new SvgException($"<{other.Name}> inside <{text.Name}> isn't supported; it holds characters and <tspan> elements", other.Line);
        }

        if (text.Name == "tspan" && text["opacity"] is { } opacity && SvgNumbers.Fraction(opacity, "opacity", text.Line) < 1)
        {
            throw new SvgException("opacity on <tspan> isn't supported; use fill-opacity", text.Line);
        }

        if (style.FontError is { } error)
        {
            throw error;
        }

        foreach (var (name, initial) in Unsupported)
        {
            if (text[name] is { } value && !initial.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                throw new SvgException($"{name}=\"{value}\" on <{text.Name}> isn't supported", text.Line);
            }
        }

        if (style.Fill.Kind == SvgPaintKind.Gradient || style.Stroke.Kind == SvgPaintKind.Gradient)
        {
            throw new SvgException($"a gradient on <{text.Name}> isn't supported; use a colour", text.Line);
        }
    }

    // One value of x, y, dx or dy; null when it isn't set. A list (a position per character) fails.
    private static double? Coordinate(SvgElement text, string name, double fontSize, double percentBase)
    {
        if (text[name] is not { } value)
        {
            return null;
        }

        var parts = value.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1)
        {
            throw new SvgException($"{name}=\"{value}\" on <{text.Name}> has several values; only one position per <{text.Name}> is supported", text.Line);
        }

        return parts.Length == 0 ? null : SvgNumbers.FontLength(parts[0], name, text.Line, fontSize, percentBase);
    }

    /// <summary>
    /// The characters of a text element and its <c>tspan</c>s, checked, with the position each piece starts at.
    /// Whitespace is collapsed over the whole text as SVG does by default (<c>xml:space="default"</c>): line breaks are
    /// removed, tabs become spaces, runs of spaces one, and the ends are trimmed (also where a piece starts elsewhere).
    /// </summary>
    public static IReadOnlyList<SvgTextPiece> Pieces(SvgElement text, SvgStyle style, double viewWidth, double viewHeight, double diagonal)
    {
        var pieces = new List<SvgTextPiece>();
        var open = new List<Start>();
        var spans = new List<SvgElement>();
        var afterSpace = true;

        Read(text, style);
        TrimEnd();
        return [.. pieces.Where(piece => piece.Text.Length > 0)];

        void Read(SvgElement element, SvgStyle own)
        {
            Check(element, own);
            var size = own.FontSize;
            open.Add(new Start(
                Coordinate(element, "x", size, viewWidth),
                Coordinate(element, "y", size, viewHeight),
                Coordinate(element, "dx", size, viewWidth),
                Coordinate(element, "dy", size, viewHeight)));
            foreach (var child in element.Children)
            {
                if (child.Name == SvgElement.Characters)
                {
                    Add(child, own);
                }
                else if (child["display"]?.Trim() != "none")
                {
                    spans.Add(child);
                    Read(child, own.Apply(child, diagonal));
                    spans.RemoveAt(spans.Count - 1);
                }
            }

            open.RemoveAt(open.Count - 1);
        }

        void Add(SvgElement characters, SvgStyle own)
        {
            // The positions of the elements that start here hold for their first character, the innermost first.
            var start = open.Aggregate(new Start(null, null, null, null), (outer, inner) => inner.Over(outer));
            var moves = start.X is not null || start.Y is not null;
            var collapsed = new StringBuilder();
            var space = afterSpace || moves;
            foreach (var c in characters.Text!)
            {
                var character = c is '\t' ? ' ' : c;
                if (character is '\n' or '\r' || (character == ' ' && space))
                {
                    continue;
                }

                collapsed.Append(character);
                space = character == ' ';
            }

            if (collapsed.Length == 0)
            {
                return;
            }

            afterSpace = space;
            if (moves)
            {
                TrimEnd();
            }

            for (var index = 0; index < open.Count; index++)
            {
                open[index] = new Start(null, null, null, null);
            }

            pieces.Add(new SvgTextPiece(collapsed.ToString(), own, start.X, start.Y, start.Dx ?? 0, start.Dy ?? 0, characters.Line, [.. spans]));
        }

        void TrimEnd()
        {
            for (var index = pieces.Count - 1; index >= 0; index--)
            {
                pieces[index] = pieces[index] with { Text = pieces[index].Text.TrimEnd(' ') };
                if (pieces[index].Text.Length > 0)
                {
                    return;
                }
            }
        }
    }

    private readonly record struct Start(double? X, double? Y, double? Dx, double? Dy)
    {
        public Start Over(Start outer) => new(X ?? outer.X, Y ?? outer.Y, Dx ?? outer.Dx, Dy ?? outer.Dy);
    }

    /// <summary>
    /// The runs of a text: its pieces by face, one after the other. The pieces from one <c>x</c> or <c>y</c> to the next
    /// are placed together by <c>text-anchor</c> (their whole width), each by its <c>dominant-baseline</c> (the first
    /// face's ascent and descent).
    /// </summary>
    public static IReadOnlyList<SvgTextRun> Layout(IReadOnlyList<SvgTextPiece> pieces, ISvgFonts fonts)
    {
        var runs = new List<SvgTextRun>(pieces.Count);
        double x = 0, y = 0;
        for (var first = 0; first < pieces.Count;)
        {
            var end = first + 1;
            while (end < pieces.Count && pieces[end] is { X: null, Y: null })
            {
                end++;
            }

            var chunk = pieces.Skip(first).Take(end - first).Select(piece => Measure(piece, fonts)).ToArray();

            // The first dx moves the text; a later one is part of its width.
            var width = chunk.Sum(piece => piece.Widths.Sum()) + pieces.Skip(first + 1).Take(end - first - 1).Sum(piece => piece.Dx);
            x = (pieces[first].X ?? x) + pieces[first].Dx - (pieces[first].Style.Anchor * width);
            y = pieces[first].Y ?? y;
            for (var index = first; index < end; index++)
            {
                var piece = pieces[index];
                var (faces, widths) = chunk[index - first];
                x += index > first ? piece.Dx : 0;
                y += piece.Dy;
                var face = faces[0].Face;
                var baseline = piece.Style.Baseline switch
                {
                    "hanging" => face.Ascent * piece.Style.FontSize,
                    "middle" or "central" => (face.Ascent + face.Descent) / 2 * piece.Style.FontSize,
                    _ => 0,
                };
                for (var i = 0; i < faces.Count; i++)
                {
                    runs.Add(new SvgTextRun(faces[i].Face, faces[i].Text, x, y + baseline, widths[i], piece.Style.FontSize) { Style = piece.Style, Spans = piece.Spans });
                    x += widths[i];
                }
            }

            first = end;
        }

        return runs;
    }

    private static (IReadOnlyList<(IFontMetrics Face, string Text)> Faces, double[] Widths) Measure(SvgTextPiece piece, ISvgFonts fonts)
    {
        try
        {
            var faces = fonts.Faces(piece.Style.FontFamily, piece.Style.Bold, piece.Style.Italic, piece.Text);
            return (faces, [.. faces.Select(face => face.Face.MeasureWidth(face.Text, piece.Style.FontSize))]);
        }
        catch (MissingGlyphException ex)
        {
            var shown = piece.Text.Length <= 40 ? piece.Text : piece.Text[..40] + "…";
            throw new SvgException($"<text>{shown}</text>: {ex.Message}", piece.Line);
        }
    }
}

/// <summary>
/// Characters of a text in one style. With <paramref name="X"/> or <paramref name="Y"/> they start there, else after the
/// piece before them.
/// </summary>
internal sealed record SvgTextPiece(
    string Text,
    SvgStyle Style,
    double? X,
    double? Y,
    double Dx,
    double Dy,
    int Line,
    IReadOnlyList<SvgElement> Spans);
