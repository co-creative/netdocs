using System.Globalization;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>Per-render settings of <see cref="DocumentTemplate.Render"/> and <see cref="DocumentTemplate.RenderAsync"/>.</summary>
public sealed record RenderSettings
{
    /// <summary>The settings used when none are given: the template's culture and the fixed creation date.</summary>
    public static RenderSettings Default { get; } = new();

    /// <summary>
    /// The culture for placeholder filters (<c>number</c>, <c>currency</c>, <c>percent</c>, <c>date</c>); overrides
    /// the template's <c>culture</c>. <see langword="null"/> keeps the template's culture (invariant when it has none).
    /// </summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>
    /// The creation and modification date written in the PDF. <see langword="null"/> writes
    /// <see cref="PdfRenderSettings.DefaultCreationDate"/>, so the same input always gives the same bytes.
    /// </summary>
    public DateTimeOffset? CreationDate { get; init; }

    /// <summary>
    /// An identifier for the record (an invoice number, a database key) used in error messages instead of its index.
    /// </summary>
    public string? RecordId { get; init; }
}
