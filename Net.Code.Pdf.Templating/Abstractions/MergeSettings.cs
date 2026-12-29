namespace Net.Code.Pdf.Templating;

/// <summary>Settings of the one PDF that <see cref="DocumentTemplate.RenderMerged"/> writes for many records.</summary>
public sealed record MergeSettings
{
    /// <summary>The settings used when none are given: single-sided, with the fixed creation date.</summary>
    public static MergeSettings Default { get; } = new();

    /// <summary>
    /// Whether the PDF is for double-sided printing: a document with an odd number of pages is followed by an empty page, so
    /// the next document starts on the front of a sheet. The last document gets no empty page.
    /// </summary>
    public bool DoubleSided { get; init; }

    /// <summary>
    /// The creation and modification date written in the PDF. <see langword="null"/> writes
    /// 2000-01-01T00:00:00Z, so the same input always gives the same bytes.
    /// </summary>
    public DateTimeOffset? CreationDate { get; init; }
}
