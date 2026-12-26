using Net.Code.Pdf.Templating.Checks;

namespace Net.Code.Pdf.Templating;

/// <summary>
/// The results of a template's checks (its <c>checks:</c> front matter) on one record, evaluated on the record's
/// layout without writing a PDF. One result per declared check, in template order.
/// </summary>
public sealed record CheckReport
{
    internal CheckReport(string template, string? record, int pageCount, IReadOnlyList<CheckResult> results)
    {
        Template = template;
        Record = record;
        PageCount = pageCount;
        Results = results;
    }

    /// <summary>The template's name.</summary>
    public string Template { get; init; }

    /// <summary>The record's identifier (<see cref="RenderSettings.RecordId"/>), or <see langword="null"/>.</summary>
    public string? Record { get; init; }

    /// <summary>The number of pages the record lays out on.</summary>
    public int PageCount { get; init; }

    /// <summary>One result per check, in the order the template declares them.</summary>
    public IReadOnlyList<CheckResult> Results { get; init; }

    /// <summary>The version of the JSON form (<c>checkVersion</c>); it rises with every breaking change of the JSON.</summary>
    public static int JsonVersion => 2;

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
public sealed record CheckResult
{
    internal CheckResult(string name, CheckKind kind, int line, CheckOutcome outcome, string? message, IReadOnlyList<CheckFailure> failures)
    {
        Name = name;
        Kind = kind;
        Line = line;
        Outcome = outcome;
        Message = message;
        Failures = failures;
    }

    /// <summary>
    /// The check's <c>name:</c>, or its kind as the front matter writes it (<c>pages</c>, <c>onPage</c>, ...).
    /// </summary>
    public string Name { get; init; }

    /// <summary>What the check verifies.</summary>
    public CheckKind Kind { get; init; }

    /// <summary>The template line of the check (its <c>- </c> line in the front matter).</summary>
    public int Line { get; init; }

    /// <summary>Passed, failed or skipped.</summary>
    public CheckOutcome Outcome { get; init; }

    /// <summary>
    /// For a failed check, what failed: the first failure with its page, line and data path, and how many more there are;
    /// for a skipped check, why (its <c>when:</c>); <see langword="null"/> for a passed check.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>Every failure of a failed check, in order; empty otherwise.</summary>
    public IReadOnlyList<CheckFailure> Failures { get; init; }
}

/// <summary>One reason a check failed.</summary>
public sealed record CheckFailure
{
    internal CheckFailure(int? page, int? line, string? dataPath, string message)
    {
        Page = page;
        Line = line;
        DataPath = dataPath;
        Message = message;
    }

    /// <summary>The 1-based page concerned, if any (none for a field that isn't shown at all).</summary>
    public int? Page { get; init; }

    /// <summary>
    /// The template line concerned, if any (the block's line; a field's declaration for <c>allFieldsShown</c>).
    /// </summary>
    public int? Line { get; init; }

    /// <summary>
    /// The data path concerned, if any: the record's JSON names with array indexes (<c>lines[2].amount</c>); for
    /// <c>allFieldsShown</c> the declared field, with <c>[]</c> for an array's items (<c>lines[].amount</c>).
    /// </summary>
    public string? DataPath { get; init; }

    /// <summary>What is wrong, for people.</summary>
    public string Message { get; init; }
}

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
