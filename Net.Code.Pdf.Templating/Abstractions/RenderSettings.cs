using System.Globalization;
using System.Xml.Linq;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>Per-render settings of <see cref="DocumentTemplate.Render"/> and <see cref="DocumentTemplate.RenderAsync"/>.</summary>
public sealed record RenderSettings
{
    /// <summary>
    /// The settings used when none are given: the template's culture and conformance level, the fixed creation date
    /// and no attachments.
    /// </summary>
    public static RenderSettings Default { get; } = new();

    /// <summary>
    /// The culture for placeholder filters (<c>number</c>, <c>currency</c>, <c>percent</c>, <c>date</c>); overrides
    /// the template's <c>culture</c>. <see langword="null"/> keeps the template's culture (invariant when it has none).
    /// </summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>
    /// The creation and modification date written in the PDF. <see langword="null"/> writes
    /// 2000-01-01T00:00:00Z, so the same input always gives the same bytes.
    /// </summary>
    public DateTimeOffset? CreationDate { get; init; }

    /// <summary>
    /// An identifier for the record (an invoice number, a database key) used in error messages instead of its index.
    /// </summary>
    public string? RecordId { get; init; }

    /// <summary>
    /// The PDF/A conformance level; overrides the template's <c>conformance</c>. <see langword="null"/> keeps the
    /// template's level (none when it has none). A conformant render needs every font embedded (declare a TrueType
    /// font; the standard fonts fail validation).
    /// </summary>
    public PdfConformance? Conformance { get; init; }

    /// <summary>
    /// Whether the PDF is tagged: a structure tree from the template's blocks (headings, paragraphs, lists, tables,
    /// figures, links), with the header, footer and decoration marked as artifacts, and the document language.
    /// Overrides the template's <c>tagged</c>; <see langword="null"/> keeps it (untagged when it has none). An
    /// <see cref="Accessibility"/> standard always tags.
    /// </summary>
    public bool? Tagged { get; init; }

    /// <summary>
    /// The accessibility standard (PDF/UA-1); overrides the template's <c>accessibility</c>. <see langword="null"/>
    /// keeps the template's (none when it has none). PDF/UA tags the PDF and needs every font declared and embedded, a
    /// <c>documentTitle</c> and headings that don't skip levels. Combines with <see cref="Conformance"/>.
    /// </summary>
    public PdfAccessibility? Accessibility { get; init; }

    /// <summary>
    /// Files embedded in the PDF and associated with the document, in this order. Attachments need PDF/A-3b or no
    /// conformance level; file names must be unique.
    /// </summary>
    public IReadOnlyList<PdfAttachment> Attachments { get; init; } = [];

    /// <summary>
    /// XMP metadata merged into the document's XMP packet, for example a profile's extension schema and properties:
    /// an <c>x:xmpmeta</c> or <c>rdf:RDF</c> document with <c>rdf:Description</c> elements. The library's own entries
    /// (PDF/A identification, title, dates, producer) win on conflict. Needs a conformance level, because only a
    /// PDF/A render has an XMP packet. The settings keep their own copy: changing the document after setting it, or
    /// the copy this property returns, doesn't change the settings.
    /// </summary>
    public XDocument? XmpMetadata
    {
        get => _xmpMetadata is null ? null : new XDocument(_xmpMetadata);
        init => _xmpMetadata = value is null ? null : new XDocument(value);
    }

    /// <summary>
    /// Whether <see cref="DocumentTemplate.RenderDocument"/> also returns the layout report of the record
    /// (<see cref="RenderedDocument.LayoutReport"/>). The PDF bytes are the same either way; the report is never
    /// embedded in the PDF. <see cref="DocumentTemplate.Render"/> and <see cref="DocumentTemplate.RenderAsync"/>
    /// return only the PDF.
    /// </summary>
    public bool IncludeLayoutReport { get; init; }

    /// <summary>The settings' own copy of <see cref="XmpMetadata"/>, without copying it again; never modify it.</summary>
    internal XDocument? XmpMetadataSnapshot => _xmpMetadata;

    private readonly XDocument? _xmpMetadata;
}
