using System.Text;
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
        foreach (var child in root.Children)
        {
            WriteElement(svg, child);
        }

        svg.Append("</svg></svg>");
        return svg.ToString();
    }

    private static void WriteElement(StringBuilder svg, SvgElement element)
    {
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
            WriteElement(svg, child);
        }

        svg.Append("</").Append(element.Name).Append('>');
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
