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
/// <para>
/// <see cref="SvgPaintOptions"/> changes two things for the playground's live preview, both off by default so the
/// approved snapshots keep their bytes: <see cref="SvgPaintOptions.SourceAttributes"/> writes each text's template
/// line and data paths as attributes, and <see cref="SvgPaintOptions.SharedFonts"/> writes the <c>@font-face</c> rules
/// once for the whole document (<see cref="SvgDocument.FontFaces"/>) instead of in every page.
/// </para>
/// </remarks>
internal static class SvgPainter
{
    public static IReadOnlyList<string> Paint(LaidOutDocument document, DocumentResources resources, CancellationToken cancellationToken = default) =>
        Paint(document, resources, SvgPaintOptions.Default, cancellationToken).Pages;

    public static SvgDocument Paint(LaidOutDocument document, DocumentResources resources, SvgPaintOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(options);

        // Shared fonts: one collector for every page, the faces written once after the last page.
        var shared = options.SharedFonts ? new PageFonts(resources, options) : null;
        var usesStandardFonts = false;
        var pages = new List<string>(document.Pages.Count);
        foreach (var page in document.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fonts = shared ?? new PageFonts(resources, options);
            pages.Add(PaintPage(page, document.PageWidth, document.PageHeight, resources, fonts, options));
            usesStandardFonts |= fonts.UsesStandardFonts;
        }

        var faces = new StringBuilder();
        shared?.WriteFaces(faces);
        return new SvgDocument(pages, faces.ToString(), usesStandardFonts);
    }

    private static string PaintPage(
        LaidOutPage page,
        double pageWidth,
        double pageHeight,
        DocumentResources resources,
        PageFonts fonts,
        SvgPaintOptions options)
    {
        var body = new StringBuilder();
        foreach (var item in page.Items)
        {
            switch (item)
            {
                case TextRun text:
                    PaintText(body, text, fonts, options);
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
        if (!options.SharedFonts)
        {
            fonts.WriteFaces(svg);
        }

        svg.Append("text{white-space:pre}\n</style>\n");
        svg.Append("<rect width=\"").Append(width).Append("\" height=\"").Append(height).Append("\" fill=\"#ffffff\"/>\n");
        svg.Append(body);
        svg.Append("</svg>\n");
        return svg.ToString();
    }

    private static void PaintText(StringBuilder svg, TextRun text, PageFonts fonts, SvgPaintOptions options)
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

        svg.Append(" fill=\"").Append(Color(text.Color)).Append('"');
        if (options.SourceAttributes)
        {
            AppendSource(svg, text);
        }

        svg.Append('>');
        AppendEscaped(svg, text.Text);
        svg.Append("</text>\n");
    }

    // data-line: the template line of the run's block. data-segments: the ranges of the text bound from placeholders,
    // as a JSON array of [offset, length, "data path"] (UTF-16 offsets into the text), so a click can find the path of
    // the character under the pointer; one attribute keeps any character a data path may hold.
    private static void AppendSource(StringBuilder svg, TextRun text)
    {
        if (text.Line is { } line)
        {
            svg.Append(" data-line=\"").Append(line.ToString(CultureInfo.InvariantCulture)).Append('"');
        }

        if (text.Segments.Count == 0)
        {
            return;
        }

        var json = new StringBuilder("[");
        foreach (var segment in text.Segments)
        {
            if (json.Length > 1)
            {
                json.Append(',');
            }

            json.Append('[').Append(segment.Offset.ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(segment.Length.ToString(CultureInfo.InvariantCulture))
                .Append(',');
            AppendJsonString(json, segment.DataPath);
            json.Append(']');
        }

        json.Append(']');
        svg.Append(" data-segments=\"");
        AppendEscaped(svg, json.ToString());
        svg.Append('"');
    }

    private static void AppendJsonString(StringBuilder json, string text)
    {
        json.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"' or '\\':
                    json.Append('\\').Append(c);
                    break;
                case < ' ':
                    json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    break;
                default:
                    json.Append(c);
                    break;
            }
        }

        json.Append('"');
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

    /// <summary>
    /// The fonts of one page (or of the whole document, with shared fonts): declared faces with the characters they
    /// write, in first-use order.
    /// </summary>
    internal sealed class PageFonts(DocumentResources resources, SvgPaintOptions options)
    {
        private readonly Dictionary<TrueTypeFontMetrics, (string Family, SortedSet<int> CodePoints)> _faces =
            new(ReferenceEqualityComparer.Instance);
        private readonly List<TrueTypeFontMetrics> _order = [];

        /// <summary>Whether a standard font wrote text (its glyphs are a browser's substitute).</summary>
        public bool UsesStandardFonts { get; private set; }

        public void AppendFont(StringBuilder svg, FontStyle style, string text)
        {
            switch (resources.GetFont(style))
            {
                case TrueTypeFontMetrics trueType:
                    if (!_faces.TryGetValue(trueType, out var face))
                    {
                        // Shared faces are named after the font, not their order, so an edit that changes which font
                        // comes first doesn't rename (and redraw) every page.
                        face = (options.SharedFonts ? StableFamily(trueType) : $"f{_faces.Count + 1}", []);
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
                    UsesStandardFonts = true;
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
                if (options.FontCache is { } cache)
                {
                    svg.Append(cache.GetOrAdd(family, metrics.Font.Data.Length, codePoints, () => FaceRule(metrics, family, codePoints)));
                }
                else
                {
                    svg.Append(FaceRule(metrics, family, codePoints));
                }
            }
        }

        internal static string FaceRule(TrueTypeFontMetrics metrics, string family, SortedSet<int> codePoints)
        {
            byte[] program;
            try
            {
                // A font whose licence forbids subsetting is embedded whole, as in the PDF.
                program = metrics.Font.AllowsSubsetting
                    ? WebFontSubsetter.Subset(metrics.Font, codePoints, family, metrics.Ligatures)
                    : metrics.Font.Data.ToArray();
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException)
            {
                throw new InvalidOperationException($"Font {metrics.DisplayName} is not a readable TrueType font: {ex.Message}", ex);
            }

            var (mime, format) = metrics.Font.IsCff ? ("font/otf", "opentype") : ("font/ttf", "truetype");
            return "@font-face{font-family:\"" + family + "\";src:url(data:" + mime + ";base64," + Convert.ToBase64String(program) +
                ") format(\"" + format + "\")}\n";
        }

        // "np-" and 8 hex digits of the MD5 of the font's display name (family and file name): the same font gets the
        // same family in every render. With its ligatures a face is another one: the subset holds them.
        internal static string StableFamily(TrueTypeFontMetrics metrics)
        {
            var hash = Pdf.Md5.HashData(Encoding.UTF8.GetBytes(metrics.Ligatures is null ? metrics.DisplayName : metrics.DisplayName + " liga"));
            return "np-" + Convert.ToHexStringLower(hash.AsSpan(0, 4));
        }

        internal static (string Family, bool Bold, bool Italic) Generic(StandardFont font) => font switch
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
