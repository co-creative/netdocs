using System.Xml.Linq;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating.Rendering.Archiving;

/// <summary>
/// The validated conformance level, attachments and caller XMP of one render, and whether it is tagged, the
/// accessibility standard and the document language (<c>/Lang</c>) of a tagged render.
/// </summary>
internal sealed record PdfArchiveOptions(
    PdfConformance Conformance,
    IReadOnlyList<PdfAttachment> Attachments,
    XDocument? XmpMetadata)
{
    /// <summary>A plain PDF: no conformance level, no attachments, no XMP, untagged.</summary>
    public static PdfArchiveOptions None { get; } = new(PdfConformance.None, [], null);

    /// <summary>Whether the PDF gets a structure tree (always with an accessibility standard).</summary>
    public bool Tagged { get; init; }

    /// <summary>The accessibility standard; anything but <see cref="PdfAccessibility.None"/> implies <see cref="Tagged"/>.</summary>
    public PdfAccessibility Accessibility { get; init; }

    /// <summary>The natural language of a tagged document, as a BCP 47 tag (<c>nl-BE</c>; <c>en</c> without a culture).</summary>
    public string Language { get; init; } = "en";
}
