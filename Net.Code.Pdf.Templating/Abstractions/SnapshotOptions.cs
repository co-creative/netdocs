using System.Text.Json;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The input of <c>template snapshot</c>: a template, the data payload, the folder of approved pages, the name
/// pattern (as for <c>render</c>) and whether to approve.
/// </summary>
internal sealed record SnapshotOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement Records,
    string ApprovedDirectory,
    string? NamePattern = null,
    bool Approve = false,
    PdfConformance? Conformance = null,
    string? AssetRoot = null);

/// <summary>How a page compares with its approved page.</summary>
internal enum SnapshotState
{
    /// <summary>The same bytes as the approved page.</summary>
    Unchanged,

    /// <summary>Different bytes from the approved page.</summary>
    Changed,

    /// <summary>No approved page of that name.</summary>
    Added,

    /// <summary>An approved page of a record that no longer has that page.</summary>
    Removed,
}

/// <summary>One page of a snapshot run: its approved file name (<c>&lt;name&gt;.page-&lt;n&gt;.svg</c>) and state.</summary>
internal sealed record SnapshotPage(string FileName, SnapshotState State, int Record, int Page);

/// <summary>
/// The result of <c>template snapshot</c>: every page in record and page order, removed pages after a record's
/// pages, and the review page when one was written.
/// </summary>
internal sealed record SnapshotResult(IReadOnlyList<SnapshotPage> Pages, string ApprovedDirectory, bool Approved, string? ReviewPath)
{
    public bool HasChanges => Pages.Any(page => page.State != SnapshotState.Unchanged);
}
