using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images.Svg;

namespace Net.Code.Pdf.Templating.Rendering.Svg;

/// <summary>
/// Writes an SVG image for an SVG page from its parsed tree (<see cref="SvgDocument"/>), never from the file: only
/// the elements the library draws are there already, and only presentation and geometry attributes are written
/// (no event handlers, no <c>style</c>, references only within the image: <c>href="#..."</c> and <c>url(#...)</c>).
/// The drawing is wrapped in an outer <c>&lt;svg&gt;</c> of the image's natural size, so stretching the result to the
/// laid-out box scales it as the PDF scales the image's form.
/// </summary>
internal static class SvgImageWriter
{
    private static readonly HashSet<string> Attributes =
    [
        "id", "x", "y", "width", "height", "viewBox", "preserveAspectRatio", "transform",
        "d", "cx", "cy", "r", "rx", "ry", "x1", "y1", "x2", "y2", "points", "fx", "fy", "fr",
        "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-linecap",
        "stroke-linejoin", "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "opacity", "color",
        "display", "visibility", "offset", "stop-color", "stop-opacity", "gradientUnits", "gradientTransform",
        "spreadMethod", "href",
    ];

    public static string Write(SvgImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        // The image's natural size in CSS pixels, which the outer viewBox keeps whatever the box's aspect ratio.
        var width = SvgPainter.Number(image.BoxWidth / SvgImage.PointsPerPixel);
        var height = SvgPainter.Number(image.BoxHeight / SvgImage.PointsPerPixel);
        var svg = new StringBuilder();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(width)
            .Append("\" height=\"").Append(height)
            .Append("\" viewBox=\"0 0 ").Append(width).Append(' ').Append(height).Append("\">");

        var root = image.Document.Root;
        svg.Append("<svg width=\"").Append(width).Append("\" height=\"").Append(height).Append('"');
        svg.Append(" viewBox=\"");
        SvgPainter.AppendEscaped(svg, root["viewBox"] ?? $"0 0 {width} {height}");
        svg.Append('"');
        if (root["preserveAspectRatio"] is { } preserve)
        {
            svg.Append(" preserveAspectRatio=\"");
            SvgPainter.AppendEscaped(svg, preserve);
            svg.Append('"');
        }

        WriteAttributes(svg, root, skip: ["x", "y", "width", "height", "viewBox", "preserveAspectRatio"]);
        svg.Append('>');
        var faces = new TextFaces(image);
        var body = new StringBuilder();
        foreach (var child in root.Children)
        {
            WriteElement(body, child, faces);
        }

        // The page's @font-face rules don't reach an image (a data: URI): its text brings its own subsets.
        faces.WriteStyle(svg);
        svg.Append(body);
        svg.Append("</svg></svg>");
        return svg.ToString();
    }

    private static void WriteElement(StringBuilder svg, SvgElement element, TextFaces faces)
    {
        if (element.Name == "text")
        {
            WriteText(svg, element, faces);
            return;
        }

        svg.Append('<').Append(element.Name);
        WriteAttributes(svg, element, skip: []);
        if (element.Children.Count == 0)
        {
            svg.Append("/>");
            return;
        }

        svg.Append('>');
        foreach (var child in element.Children)
        {
            WriteElement(svg, child, faces);
        }

        svg.Append("</").Append(element.Name).Append('>');
    }

    // A text as its runs, each a <tspan> at its laid-out position and width, in the face the PDF uses.
    private static void WriteText(StringBuilder svg, SvgElement element, TextFaces faces)
    {
        var runs = faces.RunsOf(element);
        if (runs is null)
        {
            return;
        }

        svg.Append("<text");
        WriteAttributes(svg, element, skip: ["x", "y"]);
        svg.Append(" xml:space=\"preserve\">");
        foreach (var run in runs)
        {
            svg.Append("<tspan x=\"").Append(SvgPainter.Number(run.X))
                .Append("\" y=\"").Append(SvgPainter.Number(run.Y))
                .Append("\" font-size=\"").Append(SvgPainter.Number(run.FontSize)).Append("\" ");
            faces.AppendFont(svg, run);
            WriteSpanAttributes(svg, run.Spans);
            if (run.Width > 0)
            {
                svg.Append(" textLength=\"").Append(SvgPainter.Number(run.Width)).Append("\" lengthAdjust=\"spacingAndGlyphs\"");
            }

            svg.Append('>');
            SvgPainter.AppendEscaped(svg, run.Text);
            svg.Append("</tspan>");
        }

        svg.Append("</text>");
    }

    // The colours and strokes of the <tspan>s around a run, the innermost last.
    private static void WriteSpanAttributes(StringBuilder svg, IReadOnlyList<SvgElement> spans)
    {
        if (spans.Count == 0)
        {
            return;
        }

        var merged = new SvgElement("tspan", spans[^1].Line);
        foreach (var (name, value) in spans.SelectMany(span => span.Attributes))
        {
            merged.Attributes[name] = value;
        }

        WriteAttributes(svg, merged, skip: ["id", "x", "y", "transform", "opacity"]);
    }

    /// <summary>The faces an image's text uses, each embedded once with the characters it writes.</summary>
    private sealed class TextFaces(SvgImage image)
    {
        private readonly Dictionary<TrueTypeFontMetrics, (string Family, SortedSet<int> CodePoints)> _faces = new(ReferenceEqualityComparer.Instance);
        private readonly List<TrueTypeFontMetrics> _order = [];

        // The runs of a text element: the first style it was laid out in (a <use> may draw it again).
        public IReadOnlyList<SvgTextRun>? RunsOf(SvgElement element) =>
            image.TextRuns.Where(entry => ReferenceEquals(entry.Key.Text, element)).Select(entry => entry.Value).FirstOrDefault();

        public void AppendFont(StringBuilder svg, SvgTextRun run)
        {
            switch (run.Face)
            {
                case TrueTypeFontMetrics trueType:
                    if (!_faces.TryGetValue(trueType, out var face))
                    {
                        face = (SvgPainter.PageFonts.StableFamily(trueType), []);
                        _faces[trueType] = face;
                        _order.Add(trueType);
                    }

                    foreach (var rune in run.Text.EnumerateRunes())
                    {
                        face.CodePoints.Add(rune.Value);
                    }

                    svg.Append("font-family=\"").Append(face.Family).Append("\" font-weight=\"normal\" font-style=\"normal\"");
                    break;
                case StandardFontMetrics standard:
                    var (family, bold, italic) = SvgPainter.PageFonts.Generic(standard.Font);
                    svg.Append("font-family=\"").Append(family)
                        .Append("\" font-weight=\"").Append(bold ? "bold" : "normal")
                        .Append("\" font-style=\"").Append(italic ? "italic" : "normal").Append('"');
                    break;
                case var other:
                    throw new InvalidOperationException($"Unsupported font metrics {other.GetType().Name}.");
            }
        }

        public void WriteStyle(StringBuilder svg)
        {
            if (_order.Count == 0)
            {
                return;
            }

            svg.Append("<style>\n");
            foreach (var metrics in _order)
            {
                var (family, codePoints) = _faces[metrics];
                svg.Append(SvgPainter.PageFonts.FaceRule(metrics, family, codePoints));
            }

            svg.Append("</style>");
        }
    }

    private static void WriteAttributes(StringBuilder svg, SvgElement element, string[] skip)
    {
        foreach (var (name, value) in element.Attributes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!Attributes.Contains(name) || skip.Contains(name) || !IsSafe(name, value))
            {
                continue;
            }

            svg.Append(' ').Append(name).Append("=\"");
            SvgPainter.AppendEscaped(svg, value);
            svg.Append('"');
        }
    }

    // Only references within the image: href="#id" and url(#id).
    private static bool IsSafe(string name, string value)
    {
        if (name == "href")
        {
            return value.StartsWith('#');
        }

        var at = value.IndexOf("url(", StringComparison.OrdinalIgnoreCase);
        while (at >= 0)
        {
            var target = value[(at + 4)..].TrimStart(' ', '"', '\'');
            if (!target.StartsWith('#'))
            {
                return false;
            }

            at = value.IndexOf("url(", at + 4, StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }
}
