using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Writes a laid-out document with <see cref="PdfWriter"/> in one pass. Layout coordinates (from the top-left) become
/// PDF user space (from the bottom-left). Each TrueType face is embedded once as a Type 0 subset font
/// (<see cref="PdfType0Font"/>), standard fonts are referenced with WinAnsiEncoding (<see cref="PdfStandardFont"/>),
/// and each distinct image (by content) is embedded once. Fonts, images and objects are numbered in first-use order,
/// so the output is byte-deterministic; the writer derives <c>/ID</c> from the content. With a conformance level the
/// catalog gets the sRGB output intent and the XMP packet; attachments are written in the same pass. Links become
/// link annotations with a URI action (printable, no border), which PDF/A-2 and 3 allow.
/// </summary>
internal static class PdfPainter
{
    public static byte[] Paint(
        LaidOutDocument document,
        DocumentResources resources,
        string title,
        DateTimeOffset creationDate,
        PdfArchiveOptions archive,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(archive);

        // PDF/A caps strings at 32767 bytes; the XMP title must match the information dictionary's.
        title = PdfString.TruncateText(title);

        using var output = new MemoryStream();
        var writer = new PdfWriter(output);
        var catalogReference = writer.Allocate();
        var pagesReference = writer.Allocate();

        var painter = new DocumentPainter(writer, resources);
        var kids = new PdfArray();
        foreach (var page in document.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            kids.Add(painter.PaintPage(page, pagesReference, document.PageWidth, document.PageHeight));
        }

        painter.WriteFonts();

        writer.Write(pagesReference, new PdfDictionary
        {
            ["Type"] = PdfName.Of("Pages"),
            ["Kids"] = kids,
            ["Count"] = kids.Count,
        });

        var catalog = new PdfDictionary { ["Type"] = PdfName.Of("Catalog"), ["Pages"] = pagesReference };
        if (archive.Conformance != PdfConformance.None)
        {
            var packet = XmpMetadataWriter.BuildPacket(
                title, creationDate, archive.Conformance, PdfArchiveObjects.Producer, archive.XmpMetadata);
            catalog["Metadata"] = PdfArchiveObjects.WriteMetadata(writer, packet);
            catalog["OutputIntents"] = PdfArchiveObjects.WriteOutputIntents(writer);
        }

        if (archive.Attachments.Count > 0)
        {
            var (names, associatedFiles) = PdfArchiveObjects.WriteAttachments(writer, archive.Attachments, creationDate);
            catalog["Names"] = names;
            catalog["AF"] = associatedFiles;
        }

        writer.Write(catalogReference, catalog);
        var information = writer.Add(PdfArchiveObjects.Information(title, creationDate));
        writer.Finish(catalogReference, information);
        return output.ToArray();
    }

    private sealed class DocumentPainter(PdfWriter writer, DocumentResources resources)
    {
        private readonly Dictionary<IFontMetrics, PaintedFont> _fonts = new(ReferenceEqualityComparer.Instance);
        private readonly List<PaintedFont> _fontOrder = [];
        private readonly Dictionary<string, (string Name, PdfReference Reference)> _images = new(StringComparer.Ordinal);

        public PdfReference PaintPage(LaidOutPage page, PdfReference parent, double pageWidth, double pageHeight)
        {
            var content = new PdfContentBuilder();
            var pageFonts = new SortedDictionary<string, PdfReference>(StringComparer.Ordinal);
            var pageImages = new SortedDictionary<string, PdfReference>(StringComparer.Ordinal);
            var annotations = new PdfArray();

            foreach (var item in page.Items)
            {
                switch (item)
                {
                    case TextRun text:
                        PaintText(content, text, pageHeight, pageFonts);
                        break;
                    case ImageItem image:
                        PaintImage(content, image, pageHeight, pageImages);
                        break;
                    case LineItem line:
                        content.SetStrokeColor(line.Color.R, line.Color.G, line.Color.B)
                            .SetLineWidth(line.Thickness)
                            .Line(line.X1, pageHeight - line.Y1, line.X2, pageHeight - line.Y2);
                        break;
                    case RectangleItem rectangle:
                        PaintRectangle(content, rectangle, pageHeight);
                        break;
                    case LinkItem link:
                        annotations.Add(writer.Add(LinkAnnotation(link, pageHeight)));
                        break;
                    default:
                        throw new InvalidOperationException($"Unsupported laid-out item {item.GetType().Name}.");
                }
            }

            var pageResources = new PdfDictionary();
            if (pageFonts.Count > 0)
            {
                pageResources["Font"] = ToDictionary(pageFonts);
            }

            if (pageImages.Count > 0)
            {
                pageResources["XObject"] = ToDictionary(pageImages);
            }

            var contents = writer.Add(new PdfStream(new PdfDictionary(), content.ToArray()));
            var pageDictionary = new PdfDictionary
            {
                ["Type"] = PdfName.Of("Page"),
                ["Parent"] = parent,
                ["MediaBox"] = PdfArray.Of(0, 0, pageWidth, pageHeight),
                ["Resources"] = pageResources,
                ["Contents"] = contents,
            };
            if (annotations.Count > 0)
            {
                pageDictionary["Annots"] = annotations;
            }

            return writer.Add(pageDictionary);
        }

        // A link annotation: printable (/F 4, as PDF/A requires), no border, a URI action with a 7-bit ASCII URI.
        private static PdfDictionary LinkAnnotation(LinkItem link, double pageHeight)
        {
            var bottom = pageHeight - link.Top - link.Height;
            return new PdfDictionary
            {
                ["Type"] = PdfName.Of("Annot"),
                ["Subtype"] = PdfName.Of("Link"),
                ["Rect"] = PdfArray.Of(link.X, bottom, link.X + link.Width, bottom + link.Height),
                ["Border"] = PdfArray.Of(0, 0, 0),
                ["F"] = 4,
                ["A"] = new PdfDictionary
                {
                    ["S"] = PdfName.Of("URI"),
                    ["URI"] = new PdfString(Encoding.ASCII.GetBytes(ToAsciiUri(link.Uri))),
                },
            };
        }

        /// <summary>
        /// A URI in 7-bit ASCII, as the PDF URI action requires: characters outside printable ASCII (spaces, controls,
        /// non-ASCII letters) are percent-encoded as UTF-8; everything else is kept as written.
        /// </summary>
        internal static string ToAsciiUri(string uri)
        {
            var result = new StringBuilder(uri.Length);
            Span<byte> bytes = stackalloc byte[4];
            foreach (var rune in uri.EnumerateRunes())
            {
                if (rune.Value is > 0x20 and < 0x7F)
                {
                    result.Append((char)rune.Value);
                    continue;
                }

                var length = rune.EncodeToUtf8(bytes);
                foreach (var b in bytes[..length])
                {
                    result.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
                }
            }

            return result.ToString();
        }

        /// <summary>Writes every font used, in first-use order, after the last page.</summary>
        public void WriteFonts()
        {
            foreach (var font in _fontOrder)
            {
                font.Write(writer);
            }
        }

        private void PaintText(PdfContentBuilder content, TextRun text, double pageHeight, IDictionary<string, PdfReference> pageFonts)
        {
            if (text.Text.Length == 0)
            {
                return;
            }

            var font = GetFont(resources.GetFont(text.Style));
            pageFonts[font.ResourceName] = font.Reference;

            content.SetFillColor(text.Color.R, text.Color.G, text.Color.B)
                .BeginText()
                .SetFont(font.ResourceName, text.FontSize)
                .SetTextMatrix(1, 0, 0, 1, text.X, pageHeight - text.Baseline);
            font.Show(content, text.Text);
            content.EndText();
        }

        private void PaintImage(PdfContentBuilder content, ImageItem item, double pageHeight, IDictionary<string, PdfReference> pageImages)
        {
            var image = resources.GetPdfImage(item.ImagePath);
            if (!_images.TryGetValue(image.ContentHash, out var added))
            {
                added = ($"Im{_images.Count + 1}", image.Write(writer));
                _images[image.ContentHash] = added;
            }

            pageImages[added.Name] = added.Reference;
            // The XObject's box (a unit square for an image, the natural size for an SVG) scaled to the laid-out size.
            content.DrawImage(added.Name, item.X, pageHeight - item.Top - item.Height, item.Width / image.BoxWidth, item.Height / image.BoxHeight);
        }

        private static void PaintRectangle(PdfContentBuilder content, RectangleItem rectangle, double pageHeight)
        {
            var bottom = pageHeight - rectangle.Top - rectangle.Height;

            if (rectangle.Fill is { } fill)
            {
                content.SetFillColor(fill.R, fill.G, fill.B)
                    .Rectangle(rectangle.X, bottom, rectangle.Width, rectangle.Height)
                    .Fill();
            }

            if (rectangle.Stroke is { } stroke)
            {
                content.SetStrokeColor(stroke.R, stroke.G, stroke.B)
                    .SetLineWidth(rectangle.StrokeWidth)
                    .Rectangle(rectangle.X, bottom, rectangle.Width, rectangle.Height)
                    .Stroke();
            }
        }

        private PaintedFont GetFont(IFontMetrics metrics)
        {
            if (!_fonts.TryGetValue(metrics, out var font))
            {
                var name = $"F{_fonts.Count + 1}";
                font = metrics switch
                {
                    TrueTypeFontMetrics trueType => PaintedFont.ForTrueType(new PdfType0Font(trueType.Font, writer.Allocate(), trueType.DisplayName), name),
                    StandardFontMetrics standard => PaintedFont.ForStandard(new PdfStandardFont(standard.Font, writer.Allocate()), name),
                    _ => throw new InvalidOperationException($"Unsupported font metrics {metrics.GetType().Name}.")
                };

                _fonts[metrics] = font;
                _fontOrder.Add(font);
            }

            return font;
        }

        private static PdfDictionary ToDictionary(SortedDictionary<string, PdfReference> entries)
        {
            var dictionary = new PdfDictionary();
            foreach (var (name, reference) in entries)
            {
                dictionary[name] = reference;
            }

            return dictionary;
        }
    }

    /// <summary>A font of the document: its resource name and how it encodes and writes text.</summary>
    private sealed class PaintedFont
    {
        private readonly PdfType0Font? _trueType;
        private readonly PdfStandardFont? _standard;

        private PaintedFont(string resourceName, PdfReference reference, PdfType0Font? trueType, PdfStandardFont? standard)
        {
            ResourceName = resourceName;
            Reference = reference;
            _trueType = trueType;
            _standard = standard;
        }

        public string ResourceName { get; }

        public PdfReference Reference { get; }

        public static PaintedFont ForTrueType(PdfType0Font font, string resourceName) => new(resourceName, font.Reference, font, null);

        public static PaintedFont ForStandard(PdfStandardFont font, string resourceName) => new(resourceName, font.Reference, null, font);

        public void Show(PdfContentBuilder content, string text)
        {
            if (_trueType is not null)
            {
                content.ShowGlyphs(_trueType.Encode(text));
            }
            else
            {
                content.ShowText(_standard!.Encode(text));
            }
        }

        public void Write(PdfWriter writer)
        {
            if (_standard is not null)
            {
                _standard.Write(writer);
                return;
            }

            try
            {
                _trueType!.Write(writer);
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidOperationException(
                    $"Font {_trueType!.DisplayName} is not a readable TrueType font: {ex.Message}", ex);
            }
        }
    }
}
