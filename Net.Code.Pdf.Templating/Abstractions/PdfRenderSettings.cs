namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// Settings of the PDF writer. Output is byte-deterministic: the same document, assets and settings always give
/// the same bytes, so the creation date is fixed unless the caller supplies one.
/// </summary>
internal sealed record PdfRenderSettings(DateTimeOffset? CreationDate = null)
{
    /// <summary>The creation and modification date written when <see cref="CreationDate"/> is not set.</summary>
    public static DateTimeOffset DefaultCreationDate { get; } = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
}
