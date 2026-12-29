using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Rendering.Pdf;
using Net.Code.Pdf.Templating.Rendering.Pdf.Structure;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Writes a laid-out document with <see cref="PdfWriter"/> in one pass. Layout coordinates (from the top-left) become
/// PDF user space (from the bottom-left). Each TrueType face is embedded once as a Type 0 subset font
/// (<see cref="PdfType0Font"/>), standard fonts are referenced with WinAnsiEncoding (<see cref="PdfStandardFont"/>),
/// and each distinct image (by content) is embedded once. Fonts, images and objects are numbered in first-use order,
/// so the output is byte-deterministic; the writer derives <c>/ID</c> from the content. With a conformance level the
/// catalog gets the sRGB output intent and the XMP packet; attachments are written in the same pass. Links become
/// link annotations with a URI action (printable, no border), which PDF/A-2 and 3 allow. With tagging, the content of
/// every structure element is marked content with an <c>MCID</c>, everything else an artifact, and the catalog gets the
/// structure tree (<see cref="PdfStructureTree"/>), <c>/MarkInfo</c>, <c>/Lang</c> and <c>DisplayDocTitle</c>; without
/// it none of this is written, so untagged output is unchanged.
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

        using var output = new ReusedBuffer();
        using var content = new ReusedBuffer();
        var writer = new PdfWriter(output);
        var catalogReference = writer.Allocate();
        var pagesReference = writer.Allocate();

        var structure = archive.Tagged ? new PdfStructureTree(writer, document.Structure, document.Pages.Count) : null;

        // Destinations (internal links, the outline) name pages that may come later, so then every page is allocated
        // first. Without them the objects keep their old order.
        var needsDestinations = document.OutlineLevels > 0 ||
            document.Pages.Any(page => page.Items.Any(item => item is LinkItem link && link.Uri.StartsWith('#')));
        var pageReferences = needsDestinations
            ? document.Pages.Select(_ => writer.Allocate()).ToArray()
            : null;
        var destinations = new Destinations(document, pageReferences);
        var painter = new DocumentPainter(writer, content, structure, destinations);
        painter.Start(resources);
        var kids = new PdfArray();
        for (var index = 0; index < document.Pages.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            kids.Add(painter.PaintPage(document.Pages[index], pagesReference, document.PageWidth, document.PageHeight, pageReferences?[index]));
        }

        painter.WriteFonts();
        var outline = PdfOutline.Write(writer, document, destinations);
        var structureRoot = structure?.Write();

        writer.Write(pagesReference, new PdfDictionary
        {
            ["Type"] = PdfName.Of("Pages"),
            ["Kids"] = kids,
            ["Count"] = kids.Count,
        });

        var catalog = new PdfDictionary { ["Type"] = PdfName.Of("Catalog"), ["Pages"] = pagesReference };
        if (archive.Conformance != PdfConformance.None || archive.Accessibility != PdfAccessibility.None)
        {
            var packet = XmpMetadataWriter.BuildPacket(
                title, creationDate, archive.Conformance, PdfArchiveObjects.Producer, archive.XmpMetadata, archive.Accessibility);
            catalog["Metadata"] = PdfArchiveObjects.WriteMetadata(writer, packet);
            if (archive.Conformance != PdfConformance.None)
            {
                catalog["OutputIntents"] = PdfArchiveObjects.WriteOutputIntents(writer);
            }
        }

        if (outline is not null)
        {
            catalog["Outlines"] = outline;
            catalog["PageMode"] = PdfName.Of("UseOutlines");
        }

        if (structureRoot is not null)
        {
            catalog["MarkInfo"] = new PdfDictionary { ["Marked"] = true };
            catalog["StructTreeRoot"] = structureRoot;
            catalog["Lang"] = PdfString.FromText(archive.Language);
            catalog["ViewerPreferences"] = new PdfDictionary { ["DisplayDocTitle"] = true };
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
        return output.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Writes several laid-out documents into one PDF for a printer: the pages of each after those of the one before, and every
    /// font and image once. Links, tags, the outline and what an archive needs are left out. A document isn't kept after
    /// <see cref="Add"/>.
    /// </summary>
    internal sealed class Merged : IDisposable
    {
        private readonly ReusedBuffer _output = new();
        private readonly ReusedBuffer _content = new();
        private readonly PdfArray _kids = new();
        private readonly bool _doubleSided;
        private readonly PdfWriter _writer;
        private readonly PdfReference _catalog;
        private readonly PdfReference _pages;
        private readonly DocumentPainter _painter;
        private (double Width, double Height) _lastPage;

        public Merged(bool doubleSided)
        {
            _doubleSided = doubleSided;
            _writer = new PdfWriter(_output);
            _catalog = _writer.Allocate();
            _pages = _writer.Allocate();
            _painter = new DocumentPainter(_writer, _content, structure: null, destinations: null);
        }

        public void Add(LaidOutDocument document, DocumentResources resources, CancellationToken cancellationToken)
        {
            // Every document has an even number of pages before the next one, so the next one starts on a front.
            if (_doubleSided && _kids.Count % 2 != 0)
            {
                _kids.Add(_painter.PaintPage(new LaidOutPage(0, []), _pages, _lastPage.Width, _lastPage.Height, allocated: null));
            }

            _painter.Start(resources);
            foreach (var page in document.Pages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _kids.Add(_painter.PaintPage(page, _pages, document.PageWidth, document.PageHeight, allocated: null));
            }

            _lastPage = (document.PageWidth, document.PageHeight);
        }

        public byte[] Finish(string title, DateTimeOffset creationDate)
        {
            _painter.WriteFonts();
            _writer.Write(_pages, new PdfDictionary
            {
                ["Type"] = PdfName.Of("Pages"),
                ["Kids"] = _kids,
                ["Count"] = _kids.Count,
            });
            _writer.Write(_catalog, new PdfDictionary { ["Type"] = PdfName.Of("Catalog"), ["Pages"] = _pages });
            _writer.Finish(_catalog, _writer.Add(PdfArchiveObjects.Information(title, creationDate)));
            return _output.WrittenSpan.ToArray();
        }

        public void Dispose()
        {
            _output.Dispose();
            _content.Dispose();
        }
    }

    // Without destinations no link is written.
    private sealed class DocumentPainter(PdfWriter writer, ReusedBuffer contentBuffer, PdfStructureTree? structure, Destinations? destinations)
        : Images.Svg.ISvgFontWriter
    {
        // Those of the document being painted; the fonts and images already written stay for the next one.
        private DocumentResources _resources = null!;

        private readonly Dictionary<IFontMetrics, PaintedFont> _fonts = new(ReferenceEqualityComparer.Instance);
        private readonly List<PaintedFont> _fontOrder = [];
        private readonly PdfContentBuilder _content = new(contentBuffer);
        private readonly Dictionary<string, (string Name, PdfReference Reference)> _images = new(StringComparer.Ordinal);

        /// <summary>Starts a document: what is painted next uses its fonts and images.</summary>
        public void Start(DocumentResources resources)
        {
            _resources = resources;
            _fonts.Clear();
        }

        public PdfReference PaintPage(LaidOutPage page, PdfReference parent, double pageWidth, double pageHeight, PdfReference? allocated)
        {
            var content = _content;
            content.Reset();
            var pageFonts = new SortedDictionary<string, PdfReference>(StringComparer.Ordinal);
            var pageImages = new SortedDictionary<string, PdfReference>(StringComparer.Ordinal);
            var annotations = new PdfArray();

            // Tagged: the page is allocated first, as the marked-content and annotation references name it.
            var pageReference = allocated ?? (structure is null ? null : writer.Allocate());
            var structParents = structure?.BeginPage();
            var marking = new Marking(structure, pageReference);

            foreach (var item in page.Items)
            {
                if (item is not LinkItem && !(item is TextRun { Text.Length: 0 }))
                {
                    marking.Next(content, item);
                }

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
                        if (destinations is not null)
                        {
                            annotations.Add(AddLinkAnnotation(link, destinations, pageHeight, pageReference));
                        }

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

            marking.End(content);
            var contents = writer.Add(new PdfStream(new PdfDictionary(), content.Written()));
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

            if (pageReference is null)
            {
                return writer.Add(pageDictionary);
            }

            // Tagged: the page's key in the parent tree; with annotations, the tab order follows the structure.
            if (structParents is { } key)
            {
                pageDictionary["StructParents"] = key;
                if (annotations.Count > 0)
                {
                    pageDictionary["Tabs"] = PdfName.Of("S");
                }
            }

            writer.Write(pageReference, pageDictionary);
            return pageReference;
        }

        private PdfReference AddLinkAnnotation(LinkItem link, Destinations destinations, double pageHeight, PdfReference? page)
        {
            var annotation = LinkAnnotation(link, pageHeight, destinations);
            if (structure is null || page is null || structure.AnnotationKey(link) is not { } key)
            {
                return writer.Add(annotation);
            }

            // Tagged: the annotation belongs to its Link element and describes itself with the link's text.
            annotation["StructParent"] = key;
            annotation["Contents"] = PdfString.FromText(PdfString.TruncateText(structure.DescriptionOf(link)!));
            var reference = writer.Add(annotation);
            structure.AddAnnotation(link, page, reference);
            return reference;
        }

        /// <summary>
        /// The marked content of a tagged page: consecutive items of the same structure element are one sequence
        /// with an MCID; consecutive page furniture is one artifact. Sequences never nest. Does nothing untagged.
        /// </summary>
        private sealed class Marking(PdfStructureTree? structure, PdfReference? page)
        {
            private bool _open;
            private StructureNode? _node;
            private LaidOutItem? _first;

            public void Next(PdfContentBuilder content, LaidOutItem item)
            {
                if (structure is null || page is null)
                {
                    return;
                }

                var node = structure.NodeOf(item);
                if (_open && ReferenceEquals(node, _node))
                {
                    if (node is not null)
                    {
                        structure.Continue(item, _first!);
                    }

                    return;
                }

                End(content);
                if (node is null)
                {
                    content.BeginArtifact();
                }
                else
                {
                    content.BeginMarkedContent(node.Role.ToString(), structure.Mark(node, item, page));
                }

                _open = true;
                _node = node;
                _first = item;
            }

            public void End(PdfContentBuilder content)
            {
                if (_open)
                {
                    content.EndMarkedContent();
                    _open = false;
                }
            }
        }

        // A link annotation: printable (/F 4, as PDF/A requires), no border, a URI action with a 7-bit ASCII URI, or
        // for an internal link (#id) the destination of its target.
        private static PdfDictionary LinkAnnotation(LinkItem link, double pageHeight, Destinations destinations)
        {
            var bottom = pageHeight - link.Top - link.Height;
            var annotation = new PdfDictionary
            {
                ["Type"] = PdfName.Of("Annot"),
                ["Subtype"] = PdfName.Of("Link"),
                ["Rect"] = PdfArray.Of(link.X, bottom, link.X + link.Width, bottom + link.Height),
                ["Border"] = PdfArray.Of(0, 0, 0),
                ["F"] = 4,
            };
            if (link.Uri.StartsWith('#'))
            {
                if (destinations.Of(link.Uri[1..]) is { } destination)
                {
                    annotation["Dest"] = destination;
                }
            }
            else
            {
                annotation["A"] = new PdfDictionary
                {
                    ["S"] = PdfName.Of("URI"),
                    ["URI"] = new PdfString(Encoding.ASCII.GetBytes(ToAsciiUri(link.Uri))),
                };
            }

            return annotation;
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

            var font = GetFont(_resources.GetFont(text.Style));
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
            var image = _resources.GetPdfImage(item.ImagePath);
            if (!_images.TryGetValue(image.ContentHash, out var added))
            {
                // An SVG with text shows it in the document's fonts, so its glyphs are in their subsets.
                var reference = image is Images.Svg.SvgImage { HasText: true } svg ? svg.Write(writer, this) : image.Write(writer);
                added = ($"Im{_images.Count + 1}", reference);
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

        public (string Name, PdfReference Reference) Use(IFontMetrics face)
        {
            var font = GetFont(face);
            return (font.ResourceName, font.Reference);
        }

        public void Show(PdfContentBuilder content, IFontMetrics face, string text) => GetFont(face).Show(content, text);

        private PaintedFont GetFont(IFontMetrics metrics)
        {
            if (!_fonts.TryGetValue(metrics, out var font))
            {
                // A face with and without its ligatures is one font in the PDF, and so is the font of an earlier document.
                if (_fontOrder.Find(painted => painted.IsFontOf(metrics)) is { } same)
                {
                    return _fonts[metrics] = same.With(metrics);
                }

                var name = $"F{_fontOrder.Count + 1}";
                font = metrics switch
                {
                    TrueTypeFontMetrics trueType => PaintedFont.ForTrueType(trueType, new PdfType0Font(trueType.Font, writer.Allocate(), trueType.DisplayName), name),
                    StandardFontMetrics standard => PaintedFont.ForStandard(standard, new PdfStandardFont(standard.Font, writer.Allocate()), name),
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
        private readonly List<ShapedGlyph> _glyphs = [];
        private readonly IFontMetrics _metrics;
        private readonly PdfType0Font? _trueType;
        private readonly PdfStandardFont? _standard;

        private PaintedFont(string resourceName, PdfReference reference, IFontMetrics metrics, PdfType0Font? trueType, PdfStandardFont? standard)
        {
            ResourceName = resourceName;
            Reference = reference;
            _metrics = metrics;
            _trueType = trueType;
            _standard = standard;
        }

        public string ResourceName { get; }

        public PdfReference Reference { get; }

        public static PaintedFont ForTrueType(IFontMetrics metrics, PdfType0Font font, string resourceName) => new(resourceName, font.Reference, metrics, font, null);

        public static PaintedFont ForStandard(IFontMetrics metrics, PdfStandardFont font, string resourceName) => new(resourceName, font.Reference, metrics, null, font);

        /// <summary>Whether <paramref name="metrics"/> measures this font: the same parsed file, or the same standard font.</summary>
        public bool IsFontOf(IFontMetrics metrics) => metrics switch
        {
            TrueTypeFontMetrics trueType => ReferenceEquals(_trueType?.Font, trueType.Font),
            StandardFontMetrics standard => _standard?.Font == standard.Font,
            _ => false,
        };

        /// <summary>The same font in the PDF, with its text shaped by <paramref name="metrics"/>.</summary>
        public PaintedFont With(IFontMetrics metrics) => new(ResourceName, Reference, metrics, _trueType, _standard);

        public void Show(PdfContentBuilder content, string text)
        {
            if (_metrics is StandardFontMetrics { Kerned: false })
            {
                content.ShowText(_standard!.Encode(text));
                return;
            }

            _glyphs.Clear();
            _metrics.Shape(text, _glyphs);
            if (_trueType is not null)
            {
                var encoded = _trueType.Encode(text, _glyphs);
                content.ShowGlyphs(encoded.Ids, encoded.Kerning);
            }
            else
            {
                var kerning = new double[_glyphs.Count];
                for (var i = 0; i < kerning.Length; i++)
                {
                    kerning[i] = _glyphs[i].Kerning * 1000d;
                }

                content.ShowText(_standard!.Encode(text), kerning);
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
