using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Outline.Destinations;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Services;

/// <summary>
/// Copies pages with their links. PdfPig keeps links to the web and leaves out those to a page. Its hook to keep them
/// (<see cref="PdfDocumentBuilder.AddPageOptions.CopyLinkFunc"/>) also copies the page the link went to, so a part of a split
/// document would hold pages that were cut off; these links are made again instead.
/// </summary>
internal static class PageCopier
{
    private static readonly AnnotationBorder NoBorder = new(0, 0, 0, null);

    /// <summary>
    /// Adds a page of <paramref name="source"/> to <paramref name="builder"/>. A link to a page goes to the page that
    /// <paramref name="newPage"/> gives for it in the output, and is left out when that is null.
    /// </summary>
    public static void Copy(PdfDocumentBuilder builder, PdfDocument source, int pageNumber, Func<int, int?> newPage)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(newPage);

        // Returning the action as it is changes nothing; it only tells whether the page has to be read again for its links.
        var hasPageLinks = false;
        var copy = builder.AddPage(source, pageNumber, new PdfDocumentBuilder.AddPageOptions
        {
            CopyLinkFunc = action =>
            {
                hasPageLinks |= action is GoToAction;
                return action;
            }
        });
        if (hasPageLinks)
        {
            AddPageLinks(copy, source.GetPage(pageNumber), newPage);
        }
    }

    private static void AddPageLinks(PdfPageBuilder copy, Page page, Func<int, int?> newPage)
    {
        try
        {
            foreach (var annotation in page.GetAnnotations())
            {
                if (annotation.Type == AnnotationType.Link &&
                    annotation.Action is GoToAction { Destination: { } destination } &&
                    newPage(destination.PageNumber) is { } target &&
                    RectangleOf(annotation) is { } rectangle)
                {
                    copy.AddLink(new LinkAnnotation(new GoToAction(At(target, destination)), rectangle, NoBorder));
                }
            }
        }
        catch (PdfDocumentFormatException)
        {
            // An annotation that isn't valid: the page itself is copied, with the links before it.
        }
    }

    // A place without a height would be written as the bottom of the page.
    private static ExplicitDestination At(int page, ExplicitDestination destination) =>
        destination.Type == ExplicitDestinationType.XyzCoordinates && destination.Coordinates.Top is null
            ? new ExplicitDestination(page, ExplicitDestinationType.FitPage, ExplicitDestinationCoordinates.Empty)
            : new ExplicitDestination(page, destination.Type, destination.Coordinates);

    // As written in the file: Annotation.Rectangle is turned and moved along with a rotated or cropped page.
    private static PdfRectangle? RectangleOf(Annotation annotation) =>
        annotation.AnnotationDictionary.TryGet(NameToken.Rect, out ArrayToken array) && array.Data is [NumericToken x1, NumericToken y1, NumericToken x2, NumericToken y2]
            ? new PdfRectangle(Math.Min(x1.Double, x2.Double), Math.Min(y1.Double, y2.Double), Math.Max(x1.Double, x2.Double), Math.Max(y1.Double, y2.Double))
            : null;
}
