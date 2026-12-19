using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Rendering.Svg;

/// <summary>
/// Writes each page of a laid-out document as a self-contained SVG document, from the same layout
/// <see cref="PdfPainter"/> paints: a review format, not a product. The page is its size in points (one user unit
/// per point) on a white background. Each <see cref="TextRun"/> is one <c>&lt;text&gt;</c> at its baseline with
/// <c>textLength</c> set to its measured width, so a line keeps its width whatever font a viewer uses. Declared
/// TrueType faces are embedded per page as <c>@font-face</c> data of the characters the page uses
/// (<see cref="WebFontSubsetter"/>), each face its own family (<c>f1</c>, <c>f2</c>, ... in first-use order);
/// standard fonts are named by a generic family (no glyph data is bundled for them). PNG and JPEG images are data
/// URIs; an SVG image is written again from its parsed, supported elements (<see cref="SvgImageWriter"/>) and
/// embedded as a data URI. Lines and rectangles are shapes, links <c>&lt;a&gt;</c> over a transparent area.
/// </summary>
/// <remarks>
/// The output is byte-deterministic: numbers are written with the invariant culture and at most two decimals,
/// fonts and images in first-use order, line ends are <c>\n</c>, and nothing depends on the time or the machine.
/// </remarks>
internal static class SvgPainter
{
    public static IReadOnlyList<string> Paint(LaidOutDocument document, DocumentResources resources, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resources);

        var pages = new List<string>(document.Pages.Count);
        foreach (var page in document.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pages.Add(PaintPage(page, document.PageWidth, document.PageHeight, resources));
        }

        return pages;
    }

    private static string PaintPage(LaidOutPage page, double pageWidth, double pageHeight, DocumentResources resources)
    {
        var fonts = new PageFonts(resources);
        var body = new StringBuilder();
        foreach (var item in page.Items)
        {
            switch (item)
            {
                case TextRun text:
                    PaintText(body, text, fonts);
                    break;
                case ImageItem image:
                    PaintImage(body, image, resources);
                    break;
                case LineItem line:
                    body.Append("<line x1=\"").Append(Number(line.X1))
                        .Append("\" y1=\"").Append(Number(line.Y1))
                        .Append("\" x2=\"").Append(Number(line.X2))
                        .Append("\" y2=\"").Append(Number(line.Y2))
                        .Append("\" stroke=\"").Append(Color(line.Color))
                        .Append("\" stroke-width=\"").Append(Number(line.Thickness)).Append("\"/>\n");
                    break;
                case RectangleItem rectangle:
                    PaintRectangle(body, rectangle);
                    break;
                case LinkItem link:
                    PaintLink(body, link);
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported laid-out item {item.GetType().Name}.");
            }
        }

        var width = Number(pageWidth);
        var height = Number(pageHeight);
        var svg = new StringBuilder();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(width)
            .Append("\" height=\"").Append(height)
            .Append("\" viewBox=\"0 0 ").Append(width).Append(' ').Append(height)
            .Append("\" xml:space=\"preserve\">\n");
        svg.Append("<style>\n");
        fonts.WriteFaces(svg);
        svg.Append("text{white-space:pre}\n</style>\n");
        svg.Append("<rect width=\"").Append(width).Append("\" height=\"").Append(height).Append("\" fill=\"#ffffff\"/>\n");
        svg.Append(body);
        svg.Append("</svg>\n");
        return svg.ToString();
    }

    private static void PaintText(StringBuilder svg, TextRun text, PageFonts fonts)
    {
        if (text.Text.Length == 0)
        {
            return;
        }

        svg.Append("<text x=\"").Append(Number(text.X))
            .Append("\" y=\"").Append(Number(text.Baseline))
            .Append("\" ");
        fonts.AppendFont(svg, text.Style, text.Text);
        svg.Append(" font-size=\"").Append(Number(text.FontSize)).Append('"');
        if (text.Width > 0)
        {
            svg.Append(" textLength=\"").Append(Number(text.Width)).Append("\" lengthAdjust=\"spacingAndGlyphs\"");
        }

        svg.Append(" fill=\"").Append(Color(text.Color)).Append("\">");
        AppendEscaped(svg, text.Text);
        svg.Append("</text>\n");
    }

    private static void PaintImage(StringBuilder svg, ImageItem item, DocumentResources resources)
    {
        var (info, bytes) = resources.GetImageData(item.ImagePath);
        var (mediaType, data) = info.Format switch
        {
            ImageFormat.Png => ("image/png", bytes),
            ImageFormat.Jpeg => ("image/jpeg", bytes),
            _ => ("image/svg+xml", Encoding.UTF8.GetBytes(SvgImageWriter.Write(info.Svg!))),
        };

        // Stretched to the laid-out box, as the PDF scales the image (or the SVG's box) to it.
        svg.Append("<image x=\"").Append(Number(item.X))
            .Append("\" y=\"").Append(Number(item.Top))
            .Append("\" width=\"").Append(Number(item.Width))
            .Append("\" height=\"").Append(Number(item.Height))
            .Append("\" preserveAspectRatio=\"none\" href=\"data:").Append(mediaType).Append(";base64,")
            .Append(Convert.ToBase64String(data)).Append("\"/>\n");
    }

    private static void PaintRectangle(StringBuilder svg, RectangleItem rectangle)
    {
        if (rectangle.Fill is null && rectangle.Stroke is null)
        {
            return;
        }

        svg.Append("<rect x=\"").Append(Number(rectangle.X))
            .Append("\" y=\"").Append(Number(rectangle.Top))
            .Append("\" width=\"").Append(Number(rectangle.Width))
            .Append("\" height=\"").Append(Number(rectangle.Height))
            .Append("\" fill=\"").Append(rectangle.Fill is { } fill ? Color(fill) : "none").Append('"');
        if (rectangle.Stroke is { } stroke)
        {
            svg.Append(" stroke=\"").Append(Color(stroke))
                .Append("\" stroke-width=\"").Append(Number(rectangle.StrokeWidth)).Append('"');
        }

        svg.Append("/>\n");
    }

    // Templates may only link to http, https and mailto; anything else (which validation already rejects) gets no link.
    private static void PaintLink(StringBuilder svg, LinkItem link)
    {
        if (!link.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !link.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !link.Uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        svg.Append("<a href=\"");
        AppendEscaped(svg, link.Uri);
        svg.Append("\"><rect x=\"").Append(Number(link.X))
            .Append("\" y=\"").Append(Number(link.Top))
            .Append("\" width=\"").Append(Number(link.Width))
            .Append("\" height=\"").Append(Number(link.Height))
            .Append("\" fill=\"#000000\" fill-opacity=\"0\"/></a>\n");
    }

    /// <summary>A number with at most two decimals, in the invariant culture, never <c>-0</c>.</summary>
    internal static string Number(double value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return rounded == 0 ? "0" : rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string Color(RgbColor color) =>
        string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}");

    /// <summary>Text or an attribute value escaped for XML (<c>&amp; &lt; &gt; "</c>); characters XML can't hold are dropped.</summary>
    internal static void AppendEscaped(StringBuilder svg, string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            switch (rune.Value)
            {
                case '&':
                    svg.Append("&amp;");
                    break;
                case '<':
                    svg.Append("&lt;");
                    break;
                case '>':
                    svg.Append("&gt;");
                    break;
                case '"':
                    svg.Append("&quot;");
                    break;
                case < 0x20 when rune.Value is not ('\t' or '\n' or '\r'):
                case 0xFFFE or 0xFFFF:
                    break;
                default:
                    svg.Append(rune.ToString());
                    break;
            }
        }
    }

    /// <summary>The fonts of one page: declared faces with the characters they write on it, in first-use order.</summary>
    private sealed class PageFonts(DocumentResources resources)
    {
        private readonly Dictionary<TrueTypeFontMetrics, (string Family, SortedSet<int> CodePoints)> _faces =
            new(ReferenceEqualityComparer.Instance);
        private readonly List<TrueTypeFontMetrics> _order = [];

        public void AppendFont(StringBuilder svg, FontStyle style, string text)
        {
            switch (resources.GetFont(style))
            {
                case TrueTypeFontMetrics trueType:
                    if (!_faces.TryGetValue(trueType, out var face))
                    {
                        face = ($"f{_faces.Count + 1}", []);
                        _faces[trueType] = face;
                        _order.Add(trueType);
                    }

                    foreach (var rune in text.EnumerateRunes())
                    {
                        face.CodePoints.Add(rune.Value);
                    }

                    svg.Append("font-family=\"").Append(face.Family).Append('"');
                    break;
                case StandardFontMetrics standard:
                    var (family, bold, italic) = Generic(standard.Font);
                    svg.Append("font-family=\"").Append(family).Append('"');
                    if (bold)
                    {
                        svg.Append(" font-weight=\"bold\"");
                    }

                    if (italic)
                    {
                        svg.Append(" font-style=\"italic\"");
                    }

                    break;
                case var other:
                    throw new InvalidOperationException($"Unsupported font metrics {other.GetType().Name}.");
            }
        }

        public void WriteFaces(StringBuilder svg)
        {
            foreach (var metrics in _order)
            {
                var (family, codePoints) = _faces[metrics];
                byte[] program;
                try
                {
                    // A font whose licence forbids subsetting is embedded whole, as in the PDF.
                    program = metrics.Font.AllowsSubsetting
                        ? WebFontSubsetter.Subset(metrics.Font, codePoints, family)
                        : metrics.Font.Data.ToArray();
                }
                catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException)
                {
                    throw new InvalidOperationException($"Font {metrics.DisplayName} is not a readable TrueType font: {ex.Message}", ex);
                }

                svg.Append("@font-face{font-family:\"").Append(family)
                    .Append("\";src:url(data:font/ttf;base64,").Append(Convert.ToBase64String(program))
                    .Append(") format(\"truetype\")}\n");
            }
        }

        private static (string Family, bool Bold, bool Italic) Generic(StandardFont font) => font switch
        {
            StandardFont.TimesRoman => ("serif", false, false),
            StandardFont.TimesBold => ("serif", true, false),
            StandardFont.TimesItalic => ("serif", false, true),
            StandardFont.TimesBoldItalic => ("serif", true, true),
            StandardFont.Helvetica => ("sans-serif", false, false),
            StandardFont.HelveticaBold => ("sans-serif", true, false),
            StandardFont.HelveticaOblique => ("sans-serif", false, true),
            StandardFont.HelveticaBoldOblique => ("sans-serif", true, true),
            StandardFont.Courier => ("monospace", false, false),
            StandardFont.CourierBold => ("monospace", true, false),
            StandardFont.CourierOblique => ("monospace", false, true),
            StandardFont.CourierBoldOblique => ("monospace", true, true),
            _ => ("serif", false, false),
        };
    }
}
