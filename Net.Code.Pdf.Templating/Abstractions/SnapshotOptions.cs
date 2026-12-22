using System.Text.Json;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The input of <c>template snapshot</c>: a template, the data payload, the folder of approved pages, the name
/// pattern (as for <c>render</c>) and whether to approve. With <paramref name="Cases"/>, the records are the
/// template's edge cases (the payload's first record, when there is a payload, as the base), each named after its
/// case unless there is a name pattern, and a case that doesn't bind is reported, not thrown. With
/// <paramref name="CompareOnly"/> the pages are compared and nothing is written (agent tools): the received pages are
/// returned in <see cref="SnapshotPage.Received"/> instead.
/// </summary>
internal sealed record SnapshotOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement? Records,
    string ApprovedDirectory,
    string? NamePattern = null,
    bool Approve = false,
    PdfConformance? Conformance = null,
    string? AssetRoot = null,
    bool Cases = false,
    bool CompareOnly = false);

/// <summary>How a page compares with its approved page.</summary>
internal enum SnapshotState
{
    /// <summary>The same bytes as the approved page.</summary>
    Unchanged,

    /// <summary>Different bytes from the approved page.</summary>
    Changed,

    /// <summary>No approved page of that name.</summary>
    Added,

    /// <summary>An approved page of a record that no longer has that page, or of a record no longer in the data.</summary>
    Removed,
}

/// <summary>
/// One page of a snapshot run: its approved file name (<c>&lt;name&gt;.page-&lt;n&gt;.svg</c>) and state.
/// <see cref="Record"/> is the record's index in the data, or null for a page of a record no longer in it.
/// </summary>
internal sealed record SnapshotPage(string FileName, SnapshotState State, int? Record, int Page)
{
    /// <summary>The name of the edge case (with <c>--cases</c>), or null.</summary>
    public string? Case { get; init; }

    /// <summary>The received page (SVG) of a changed or added page in a compare-only run; null otherwise.</summary>
    public string? Received { get; init; }
}

/// <summary>
/// The result of <c>template snapshot</c>: every page in record and page order, removed pages after a record's
/// pages, and the review page when one was written. <see cref="CaseErrors"/>: the edge cases that didn't bind (with
/// <c>--cases</c>), with the reason; they have no pages.
/// </summary>
internal sealed record SnapshotResult(IReadOnlyList<SnapshotPage> Pages, string ApprovedDirectory, bool Approved, string? ReviewPath)
{
    public bool HasChanges => Pages.Any(page => page.State != SnapshotState.Unchanged);

    public IReadOnlyList<(int Record, string Case, string Error)> CaseErrors { get; init; } = [];
}
