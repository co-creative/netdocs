namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// How an attachment relates to the document (the PDF <c>/AFRelationship</c>), as PDF/A-3 requires it to be stated.
/// </summary>
public enum AttachmentRelationship
{
    /// <summary>The relationship is not known or none of the others.</summary>
    Unspecified,

    /// <summary>The original source the document was created from (for example the source of a conversion).</summary>
    Source,

    /// <summary>Data the document's content was derived from or is a visual representation of (a data export, a CSV).</summary>
    Data,

    /// <summary>An alternative representation of the document's content (for example a structured XML invoice).</summary>
    Alternative,

    /// <summary>A supplement to the document's content (not an alternative representation).</summary>
    Supplement
}

/// <summary>
/// A file embedded in the rendered PDF and associated with the document: it appears in a PDF reader's attachment
/// list and can be extracted byte-for-byte. Attachments need PDF/A-3b or no conformance level. The library never
/// interprets the content: what is attached, and why, is the caller's business.
/// </summary>
/// <param name="FileName">The file name shown in the attachment list (no directory); unique within a document.</param>
/// <param name="Content">The file's bytes.</param>
/// <param name="MimeType">The MIME type, <c>type/subtype</c> without parameters, for example <c>application/xml</c>.</param>
public sealed record PdfAttachment(string FileName, ReadOnlyMemory<byte> Content, string MimeType)
{
    /// <summary>How the file relates to the document; <see cref="AttachmentRelationship.Unspecified"/> by default.</summary>
    public AttachmentRelationship Relationship { get; init; } = AttachmentRelationship.Unspecified;

    /// <summary>An optional description shown by PDF readers.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// The file's modification date. <see langword="null"/> writes the document's creation date, so the same input
    /// always gives the same bytes.
    /// </summary>
    public DateTimeOffset? ModificationDate { get; init; }

    /// <summary>Creates an attachment from a stream, read to its end now; the caller keeps owning the stream.</summary>
    public static PdfAttachment FromStream(string fileName, Stream content, string mimeType)
    {
        ArgumentNullException.ThrowIfNull(content);

        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        return new PdfAttachment(fileName, buffer.ToArray(), mimeType);
    }

    /// <inheritdoc cref="FromStream"/>
    public static async Task<PdfAttachment> FromStreamAsync(
        string fileName,
        Stream content,
        string mimeType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return new PdfAttachment(fileName, buffer.ToArray(), mimeType);
    }
}
