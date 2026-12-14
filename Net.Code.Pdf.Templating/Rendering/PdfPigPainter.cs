using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics.Operations.PathConstruction;
using UglyToad.PdfPig.Graphics.Operations.PathPainting;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Writes a laid-out document with the PdfPig writer. Fonts and images are added in first-use order, standard
/// fonts are referenced and TrueType fonts embedded. With a conformance level PdfPig adds the sRGB output intent and
/// the XMP packet (identification, merged with <see cref="XmpMetadataWriter"/>'s entries); attachments are appended
/// by <see cref="AttachmentWriter"/>. The output is byte-deterministic: fixed dates and a content-derived <c>/ID</c>,
/// computed last over the complete file.
/// </summary>
internal static class PdfPigPainter
{
    public static byte[] Paint(
        LaidOutDocument document,
        DocumentResources resources,
        string title,
        DateTimeOffset creationDate,
        PdfArchiveOptions archive)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(archive);

        var pdfDate = PdfDates.ToPdfDate(creationDate);

        byte[] bytes;
        using (var builder = new PdfDocumentBuilder())
        {
            if (archive.Conformance == PdfConformance.None)
            {
                builder.DocumentInformation.Title = title;
            }
            else
            {
                builder.ArchiveStandard = archive.Conformance == PdfConformance.PdfA2B ? PdfAStandard.A2B : PdfAStandard.A3B;

                // PdfPig writes Title to XMP as plain text, but dc:title is a language alternative in PDF/A: the
                // library writes dc:title itself and puts Title in the document information dictionary directly.
                builder.DocumentInformation.CustomMetadata["Title"] = title;
                builder.XmpMetadata = XmpMetadataWriter.Build(title, creationDate, archive.XmpMetadata);
            }

            builder.DocumentInformation.CreationDate = pdfDate;
            builder.DocumentInformation.ModifiedDate = pdfDate;

            var painter = new PagePainter(builder, resources);
            foreach (var page in document.Pages)
            {
                painter.Paint(builder.AddPage(document.PageWidth, document.PageHeight), page, document.PageHeight);
            }

            bytes = builder.Build();
        }

        bytes = AttachmentWriter.Append(bytes, archive.Attachments, creationDate);
        DeterministicPdfId.Apply(bytes);
        return bytes;
    }

    private sealed class PagePainter(PdfDocumentBuilder builder, DocumentResources resources)
    {
        private readonly Dictionary<IFontMetrics, EmbeddedFace> _faces = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, PdfPageBuilder.AddedImage> _images = new(StringComparer.Ordinal);

        public void Paint(PdfPageBuilder page, LaidOutPage laidOut, double pageHeight)
        {
            foreach (var item in laidOut.Items)
            {
                switch (item)
                {
                    case TextRun text:
                        PaintText(page, text, pageHeight);
                        break;
                    case ImageItem image:
                        PaintImage(page, image, pageHeight);
                        break;
                    case LineItem line:
                        page.SetStrokeColor(line.Color.R, line.Color.G, line.Color.B);
                        page.DrawLine(
                            new PdfPoint(line.X1, pageHeight - line.Y1),
                            new PdfPoint(line.X2, pageHeight - line.Y2),
                            line.Thickness);
                        break;
                    case RectangleItem rectangle:
                        PaintRectangle(page, rectangle, pageHeight);
                        break;
                    default:
                        throw new InvalidOperationException($"Unsupported laid-out item {item.GetType().Name}.");
                }
            }

            page.ResetColor();
        }

        private void PaintText(PdfPageBuilder page, TextRun text, double pageHeight)
        {
            if (text.Text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') >= 0)
            {
                throw new InvalidOperationException(
                    "The PdfPig writer cannot write characters outside the Basic Multilingual Plane.");
            }

            var metrics = resources.GetFont(text.Style);
            var face = GetFace(metrics);
            var baseline = pageHeight - text.Baseline;
            page.SetTextAndFillColor(text.Color.R, text.Color.G, text.Color.B);

            if (text.Text.Length == 0)
            {
                page.AddText(text.Text, text.FontSize, new PdfPoint(text.X, baseline), face.FirstCopy());
                return;
            }

            // A run whose characters live in different copies of the face is written as one segment per copy,
            // each placed at the advance width of the characters before it.
            var x = text.X;
            var start = 0;
            var copy = face.CopyFor(text.Text[0]);
            for (var i = 1; i <= text.Text.Length; i++)
            {
                var next = i < text.Text.Length ? face.CopyFor(text.Text[i]) : -1;
                if (next == copy)
                {
                    continue;
                }

                var segment = text.Text[start..i];
                page.AddText(segment, text.FontSize, new PdfPoint(x, baseline), face.GetCopy(copy));
                x += metrics.MeasureWidth(segment, text.FontSize);
                start = i;
                copy = next;
            }
        }

        private void PaintImage(PdfPageBuilder page, ImageItem image, double pageHeight)
        {
            var bottom = pageHeight - image.Top - image.Height;
            var rectangle = new PdfRectangle(image.X, bottom, image.X + image.Width, bottom + image.Height);

            if (_images.TryGetValue(image.ImagePath, out var added))
            {
                page.AddImage(added, rectangle);
                return;
            }

            var bytes = resources.GetImageBytes(image.ImagePath);
            _images[image.ImagePath] = resources.GetImage(image.ImagePath).Format == ImageFormat.Png
                ? page.AddPng(bytes, rectangle)
                : page.AddJpeg(bytes, rectangle);
        }

        private static void PaintRectangle(PdfPageBuilder page, RectangleItem rectangle, double pageHeight)
        {
            var bottom = pageHeight - rectangle.Top - rectangle.Height;

            if (rectangle.Fill is { } fill)
            {
                page.SetTextAndFillColor(fill.R, fill.G, fill.B);
                page.CurrentStream.Operations.Add(new AppendRectangle(rectangle.X, bottom, rectangle.Width, rectangle.Height));
                page.CurrentStream.Operations.Add(FillPathNonZeroWinding.Value);
            }

            if (rectangle.Stroke is { } stroke)
            {
                page.SetStrokeColor(stroke.R, stroke.G, stroke.B);
                page.DrawRectangle(new PdfPoint(rectangle.X, bottom), rectangle.Width, rectangle.Height, rectangle.StrokeWidth, fill: false);
            }
        }

        private EmbeddedFace GetFace(IFontMetrics metrics)
        {
            if (!_faces.TryGetValue(metrics, out var face))
            {
                face = metrics switch
                {
                    TrueTypeFontMetrics trueType => new EmbeddedFace(() => builder.AddTrueTypeFont(trueType.FontBytes), EmbeddedFace.TrueTypeCapacity),
                    StandardFontMetrics standard => new EmbeddedFace(() => builder.AddStandard14Font(Enum.Parse<UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font>(standard.Font.ToString())), capacity: null),
                    _ => throw new InvalidOperationException($"Unsupported font metrics {metrics.GetType().Name}.")
                };

                _faces[metrics] = face;
            }

            return face;
        }
    }

    /// <summary>
    /// One font face of the document, added to the PDF as one or more copies. PdfPig 0.1.16 writes a TrueType font
    /// as a simple font with one-byte character codes, so one added copy holds at most 255 distinct characters;
    /// characters beyond that go to a further copy of the same file. Characters are assigned to copies in first-use
    /// order, so the output stays deterministic. Standard fonts have no such limit and use a single copy.
    /// </summary>
    private sealed class EmbeddedFace(Func<PdfDocumentBuilder.AddedFont> addCopy, int? capacity)
    {
        public const int TrueTypeCapacity = 255;

        private readonly List<PdfDocumentBuilder.AddedFont> _copies = [];
        private readonly Dictionary<char, int> _copyByCharacter = [];
        private int _charactersInLastCopy;

        public PdfDocumentBuilder.AddedFont FirstCopy()
        {
            if (_copies.Count == 0)
            {
                _copies.Add(addCopy());
            }

            return _copies[0];
        }

        public PdfDocumentBuilder.AddedFont GetCopy(int index) => _copies[index];

        /// <summary>The index of the copy that writes <paramref name="character"/>, adding a copy when needed.</summary>
        public int CopyFor(char character)
        {
            if (capacity is not { } limit)
            {
                FirstCopy();
                return 0;
            }

            if (_copyByCharacter.TryGetValue(character, out var index))
            {
                return index;
            }

            if (_copies.Count == 0 || _charactersInLastCopy == limit)
            {
                _copies.Add(addCopy());
                _charactersInLastCopy = 0;
            }

            _charactersInLastCopy++;
            index = _copies.Count - 1;
            _copyByCharacter[character] = index;
            return index;
        }
    }
}
