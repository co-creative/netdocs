using Net.Code.Pdf.Templating.Checks;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The results of a template's checks (its <c>checks:</c> front matter) on one record, evaluated on the record's
/// layout without writing a PDF. One result per declared check, in template order.
/// </summary>
/// <param name="Template">The template's name.</param>
/// <param name="Record">The record's identifier (<see cref="RenderSettings.RecordId"/>), or <see langword="null"/>.</param>
/// <param name="PageCount">The number of pages the record lays out on.</param>
/// <param name="Results">One result per check, in the order the template declares them.</param>
public sealed record CheckReport(
    string Template,
    string? Record,
    int PageCount,
    IReadOnlyList<CheckResult> Results)
{
    /// <summary>The version of the JSON form (<c>checkVersion</c>); it rises with every breaking change of the JSON.</summary>
    public const int Version = 2;

    /// <summary>
    /// Why the record couldn't be laid out and checked (it doesn't match the data declaration, a standard font can't
    /// write one of its characters, a declared font has no glyph for one), or <see langword="null"/>. Only set for an
    /// edge case (<c>template check --cases</c>), which is reported instead of stopping the run; the report then has
    /// no results and 0 pages.
    /// </summary>
    public string? Error { get; init; }

    /// <summary>Whether the record was checked (<see cref="Error"/> is <see langword="null"/>) and no check failed (passed and skipped checks don't fail).</summary>
    public bool Passed => Error is null && Results.All(result => result.Outcome != CheckOutcome.Failed);

    /// <summary>The checks that failed, in template order.</summary>
    public IEnumerable<CheckResult> Failures => Results.Where(result => result.Outcome == CheckOutcome.Failed);

    /// <summary>
    /// The report as JSON: camelCase names, a fixed order of properties and items, indented with <c>\n</c> line ends,
    /// so the same input gives the same bytes on every OS.
    /// </summary>
    public string ToJson() => CheckReportJson.Write(this);
}

/// <summary>The result of one check on one record.</summary>
/// <param name="Name">The check's <c>name:</c>, or its kind as the front matter writes it (<c>pages</c>, <c>onPage</c>, ...).</param>
/// <param name="Kind">What the check verifies.</param>
/// <param name="Line">The template line of the check (its <c>- </c> line in the front matter).</param>
/// <param name="Outcome">Passed, failed or skipped.</param>
/// <param name="Message">
/// For a failed check, what failed: the first failure with its page, line and data path, and how many more there are;
/// for a skipped check, why (its <c>when:</c>); <see langword="null"/> for a passed check.
/// </param>
/// <param name="Failures">Every failure of a failed check, in order; empty otherwise.</param>
public sealed record CheckResult(
    string Name,
    CheckKind Kind,
    int Line,
    CheckOutcome Outcome,
    string? Message,
    IReadOnlyList<CheckFailure> Failures);

/// <summary>One reason a check failed.</summary>
/// <param name="Page">The 1-based page concerned, if any (none for a field that isn't shown at all).</param>
/// <param name="Line">The template line concerned, if any (the block's line; a field's declaration for <c>allFieldsShown</c>).</param>
/// <param name="DataPath">
/// The data path concerned, if any: the record's JSON names with array indexes (<c>lines[2].amount</c>); for
/// <c>allFieldsShown</c> the declared field, with <c>[]</c> for an array's items (<c>lines[].amount</c>).
/// </param>
/// <param name="Message">What is wrong, for people.</param>
public sealed record CheckFailure(int? Page, int? Line, string? DataPath, string Message);

/// <summary>The kinds of check, as the front matter writes them: <c>pages</c>, <c>onPage</c>, <c>shown</c>, <c>noEvents</c>, <c>allFieldsShown</c>.</summary>
public enum CheckKind
{
    /// <summary><c>pages: { max: n }</c> or <c>pages: { exactly: n }</c>: the number of pages.</summary>
    Pages,

    /// <summary><c>onPage: { field: path, page: first|last|n }</c>: the field's value is printed on that page.</summary>
    OnPage,

    /// <summary><c>shown: [path, ...]</c>: each field's value is printed somewhere.</summary>
    Shown,

    /// <summary><c>noEvents: [OVERFLOW, ...]</c> or <c>noEvents: all</c>: the layout has none of these events.</summary>
    NoEvents,

    /// <summary><c>allFieldsShown: true</c>: every field of the data shape is used by the template.</summary>
    AllFieldsShown
}

/// <summary>How a check ended.</summary>
public enum CheckOutcome
{
    /// <summary>The check holds.</summary>
    Passed,

    /// <summary>The check doesn't hold; see <see cref="CheckResult.Failures"/>.</summary>
    Failed,

    /// <summary>The check's <c>when:</c> is false for this record, so it wasn't evaluated.</summary>
    Skipped
}
