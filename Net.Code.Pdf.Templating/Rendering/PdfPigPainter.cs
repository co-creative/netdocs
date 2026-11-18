using System.Globalization;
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
/// fonts are referenced and TrueType fonts embedded. The output is byte-deterministic: fixed dates and a
/// content-derived <c>/ID</c>.
/// </summary>
internal static class PdfPigPainter
{
    public static byte[] Paint(LaidOutDocument document, DocumentResources resources, string title, DateTimeOffset creationDate)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resources);

        var pdfDate = "D:" + creationDate.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z";

        byte[] bytes;
        using (var builder = new PdfDocumentBuilder())
        {
            builder.DocumentInformation.Title = title;
            builder.DocumentInformation.CreationDate = pdfDate;
            builder.DocumentInformation.ModifiedDate = pdfDate;

            var painter = new PagePainter(builder, resources);
            foreach (var page in document.Pages)
            {
                painter.Paint(builder.AddPage(document.PageWidth, document.PageHeight), page, document.PageHeight);
            }

            bytes = builder.Build();
        }

        DeterministicPdfId.Apply(bytes);
        return bytes;
    }

    private sealed class PagePainter(PdfDocumentBuilder builder, DocumentResources resources)
    {
        private readonly Dictionary<IFontMetrics, PdfDocumentBuilder.AddedFont> _fonts = new(ReferenceEqualityComparer.Instance);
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
            var font = GetFont(text.Style);
            page.SetTextAndFillColor(text.Color.R, text.Color.G, text.Color.B);
            page.AddText(text.Text, text.FontSize, new PdfPoint(text.X, pageHeight - text.Baseline), font);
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

        private PdfDocumentBuilder.AddedFont GetFont(FontStyle style)
        {
            var metrics = resources.GetFont(style);
            if (_fonts.TryGetValue(metrics, out var added))
            {
                return added;
            }

            added = metrics switch
            {
                TrueTypeFontMetrics trueType => builder.AddTrueTypeFont(trueType.FontBytes),
                StandardFontMetrics standard => builder.AddStandard14Font(standard.Font),
                _ => throw new InvalidOperationException($"Unsupported font metrics {metrics.GetType().Name}.")
            };

            _fonts[metrics] = added;
            return added;
        }
    }
}
