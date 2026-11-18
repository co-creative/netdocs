using System.Xml.Linq;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating.Rendering.Archiving;

/// <summary>The validated conformance level, attachments and caller XMP of one render.</summary>
internal sealed record PdfArchiveOptions(
    PdfConformance Conformance,
    IReadOnlyList<PdfAttachment> Attachments,
    XDocument? XmpMetadata)
{
    /// <summary>A plain PDF: no conformance level, no attachments, no XMP.</summary>
    public static PdfArchiveOptions None { get; } = new(PdfConformance.None, [], null);
}
