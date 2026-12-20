using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating.Checks;

/// <summary>
/// A check of the <c>checks:</c> front matter: its kind and arguments, its optional <c>name:</c> and <c>when:</c>, and
/// the line of its <c>- </c>.
/// </summary>
internal abstract record TemplateCheck(string? Name, int Line, CheckCondition? When)
{
    public abstract CheckKind Kind { get; }

    /// <summary>The name results show: the <c>name:</c>, else the kind as the front matter writes it.</summary>
    public string DisplayName => Name ?? KindName(Kind);

    /// <summary>The field paths the check names (its fields and its <c>when:</c>), with the line they are on.</summary>
    public virtual IEnumerable<CheckPath> Paths => When?.Paths ?? [];

    /// <summary>The kinds as the front matter writes them.</summary>
    public static readonly string[] KindNames = ["pages", "onPage", "shown", "noEvents", "allFieldsShown"];

    public static string KindName(CheckKind kind) => KindNames[(int)kind];
}

/// <summary><c>pages: { max: n }</c> or <c>pages: { exactly: n }</c>.</summary>
internal sealed record PagesCheck(string? Name, int Line, CheckCondition? When, int? Max, int? Exactly)
    : TemplateCheck(Name, Line, When)
{
    public override CheckKind Kind => CheckKind.Pages;
}

/// <summary><c>onPage: { field: path, page: first|last|n }</c>; <see cref="Page"/> is 0 for <c>last</c>.</summary>
internal sealed record OnPageCheck(string? Name, int Line, CheckCondition? When, CheckPath Field, int Page)
    : TemplateCheck(Name, Line, When)
{
    public const int LastPage = 0;

    public override CheckKind Kind => CheckKind.OnPage;

    public override IEnumerable<CheckPath> Paths => base.Paths.Prepend(Field);
}

/// <summary><c>shown: [path, ...]</c>.</summary>
internal sealed record ShownCheck(string? Name, int Line, CheckCondition? When, IReadOnlyList<CheckPath> Fields)
    : TemplateCheck(Name, Line, When)
{
    public override CheckKind Kind => CheckKind.Shown;

    public override IEnumerable<CheckPath> Paths => Fields.Concat(base.Paths);
}

/// <summary><c>noEvents: [OVERFLOW, ...]</c> or <c>noEvents: all</c>.</summary>
internal sealed record NoEventsCheck(string? Name, int Line, CheckCondition? When, IReadOnlyList<LayoutEventType> Events)
    : TemplateCheck(Name, Line, When)
{
    public override CheckKind Kind => CheckKind.NoEvents;
}

/// <summary><c>allFieldsShown: true</c>.</summary>
internal sealed record AllFieldsShownCheck(string? Name, int Line, CheckCondition? When)
    : TemplateCheck(Name, Line, When)
{
    public override CheckKind Kind => CheckKind.AllFieldsShown;
}

/// <summary>A check's <c>when:</c>.</summary>
internal abstract record CheckCondition
{
    public abstract IEnumerable<CheckPath> Paths { get; }
}

/// <summary>
/// <c>when: field</c>, <c>when: not field</c> or <c>when: field == value</c>: true as <c>:::if</c> would evaluate it.
/// </summary>
internal sealed record FieldCondition(CheckPath Field, Services.ConditionExpression Condition) : CheckCondition
{
    public override IEnumerable<CheckPath> Paths => [Field];

    public override string ToString() => Condition.ToString();
}

/// <summary><c>when: { count: array, max: n }</c> or <c>min: n</c>: the array's number of items.</summary>
internal sealed record CountCondition(CheckPath Array, int? Max, int? Min) : CheckCondition
{
    public override IEnumerable<CheckPath> Paths => [Array];
}

/// <summary>
/// A field path in a check: names separated by <c>.</c>, each optionally followed by <c>[]</c> (every item of an
/// array) or <c>[n]</c> (item n, from 0); a segment that is a number is an index too (<c>lines.0.amount</c>).
/// </summary>
internal sealed record CheckPath(IReadOnlyList<CheckPathSegment> Segments, int Line)
{
    /// <summary>Whether a segment is <c>[]</c>.</summary>
    public bool HasWildcard => Segments.Any(segment => segment.Index == CheckPathSegment.Every);

    /// <summary>The path as the template's conditions write it (<c>lines.0.amount</c>); only without <c>[]</c>.</summary>
    public string ToDottedPath()
    {
        var builder = new StringBuilder();
        foreach (var segment in Segments)
        {
            if (builder.Length != 0)
            {
                builder.Append('.');
            }

            builder.Append(segment.Name ?? segment.Index.ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    public override string ToString()
    {
        var builder = new StringBuilder();
        foreach (var segment in Segments)
        {
            if (segment.Name is { } name)
            {
                if (builder.Length != 0)
                {
                    builder.Append('.');
                }

                builder.Append(name);
            }
            else
            {
                builder.Append(segment.Index == CheckPathSegment.Every
                    ? "[]"
                    : $"[{segment.Index.ToString(CultureInfo.InvariantCulture)}]");
            }
        }

        return builder.ToString();
    }
}

/// <summary>A member (<see cref="Name"/>) or an index (<see cref="Index"/>; <see cref="Every"/> for <c>[]</c>).</summary>
internal sealed record CheckPathSegment(string? Name, int Index)
{
    public const int Every = -1;

    public static CheckPathSegment Member(string name) => new(name, 0);

    public static CheckPathSegment Item(int index) => new(null, index);
}
