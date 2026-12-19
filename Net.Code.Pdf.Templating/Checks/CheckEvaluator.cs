using System.Globalization;
using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Checks;

/// <summary>
/// Evaluates a template's checks on one record's layout report. Fields are found by data path, not by text: a field
/// is shown where a text run has a non-empty range bound from its path (or from a path under it), so formatting and
/// repeated values never confuse it. A path with <c>[]</c> stands for every item the record has.
/// </summary>
internal static class CheckEvaluator
{
    public static CheckReport Evaluate(
        MarkdownTemplateDocumentCompiler compiler,
        JsonElement record,
        RecordReference recordReference,
        LayoutReport report)
    {
        var shown = ShownPaths(report);
        var results = new List<CheckResult>();
        foreach (var check in compiler.Definition.Checks)
        {
            if (Skip(compiler, check, record, recordReference) is { } reason)
            {
                results.Add(new CheckResult(check.DisplayName, check.Kind, check.Line, CheckOutcome.Skipped, reason, []));
                continue;
            }

            var failures = check switch
            {
                PagesCheck pages => Pages(pages, report),
                OnPageCheck onPage => OnPage(onPage, record, report, shown),
                ShownCheck shownCheck => Shown(shownCheck, record, shown),
                NoEventsCheck noEvents => NoEvents(noEvents, report),
                _ => [.. compiler.UnusedFields.Select(field => new CheckFailure(
                    null,
                    field.Line,
                    field.Path,
                    $"'{field.Path}' is in the data but no placeholder, condition or rowsFrom uses it"))]
            };

            results.Add(failures.Count == 0
                ? new CheckResult(check.DisplayName, check.Kind, check.Line, CheckOutcome.Passed, null, [])
                : new CheckResult(check.DisplayName, check.Kind, check.Line, CheckOutcome.Failed, Summary(failures), failures));
        }

        return new CheckReport(report.Template, report.Record, report.Pages.Count, results);
    }

    // Why the check is skipped (its when is false), or null to evaluate it.
    private static string? Skip(MarkdownTemplateDocumentCompiler compiler, TemplateCheck check, JsonElement record, RecordReference recordReference)
    {
        switch (check.When)
        {
            case FieldCondition field:
                var value = compiler.IsConditionTrue(record, field.Field.ToDottedPath(), recordReference, check.Line);
                return value != field.Negate ? null : $"when '{field}' is false";
            case CountCondition count:
                var items = compiler.CountItems(record, count.Array.ToDottedPath(), recordReference, check.Line);
                if (count.Max is { } max && items > max)
                {
                    return $"when: {count.Array} has {Plural(items, "item")}, max {Number(max)}";
                }

                if (count.Min is { } min && items < min)
                {
                    return $"when: {count.Array} has {Plural(items, "item")}, min {Number(min)}";
                }

                return null;
            default:
                return null;
        }
    }

    private static List<CheckFailure> Pages(PagesCheck check, LayoutReport report)
    {
        var count = report.Pages.Count;
        if (check.Max is { } max && count > max)
        {
            return [new CheckFailure(max + 1, FirstLine(report, max + 1), null, $"{Plural(count, "page")}, max {Number(max)}")];
        }

        if (check.Exactly is { } exactly && count != exactly)
        {
            var page = count > exactly ? exactly + 1 : (int?)null;
            return [new CheckFailure(page, page is { } p ? FirstLine(report, p) : null, null, $"{Plural(count, "page")}, expected exactly {Number(exactly)}")];
        }

        return [];
    }

    private static List<CheckFailure> OnPage(OnPageCheck check, JsonElement record, LayoutReport report, List<ShownText> shown)
    {
        var count = report.Pages.Count;
        var target = check.Page == OnPageCheck.LastPage ? count : check.Page;
        var pageName = check.Page switch
        {
            1 => "the first page",
            OnPageCheck.LastPage => "the last page",
            _ => $"page {Number(check.Page)}"
        };
        if (target > count)
        {
            return [new CheckFailure(null, null, check.Field.ToString(), $"{pageName} doesn't exist: the document has {Plural(count, "page")}")];
        }

        var failures = new List<CheckFailure>();
        foreach (var path in Expand(record, check.Field))
        {
            var found = shown.Where(item => Covers(path, item.DataPath)).ToList();
            if (found.Count == 0)
            {
                failures.Add(new CheckFailure(null, null, path, $"'{path}' is not shown"));
            }
            else if (!found.Any(item => item.Page == target))
            {
                var pages = found.Select(item => item.Page).Distinct().Order().ToList();
                failures.Add(new CheckFailure(
                    found[0].Page,
                    found[0].Line,
                    path,
                    $"'{path}' is on {(pages.Count == 1 ? "page" : "pages")} {string.Join(", ", pages.Select(Number))}, not on {pageName} (page {Number(target)})"));
            }
        }

        return failures;
    }

    private static List<CheckFailure> Shown(ShownCheck check, JsonElement record, List<ShownText> shown)
    {
        var failures = new List<CheckFailure>();
        foreach (var field in check.Fields)
        {
            foreach (var path in Expand(record, field))
            {
                if (!shown.Any(item => Covers(path, item.DataPath)))
                {
                    failures.Add(new CheckFailure(null, null, path, $"'{path}' is not shown"));
                }
            }
        }

        return failures;
    }

    private static List<CheckFailure> NoEvents(NoEventsCheck check, LayoutReport report) =>
        [.. report.Events
            .Where(layoutEvent => check.Events.Contains(layoutEvent.Type))
            .Select(layoutEvent => new CheckFailure(
                layoutEvent.Page,
                layoutEvent.Line,
                layoutEvent.DataPath,
                $"{LayoutReportJson.EventName(layoutEvent.Type)}: {layoutEvent.Message.TrimEnd('.')}"))];

    // The first failure with where it is, and how many more there are.
    private static string Summary(IReadOnlyList<CheckFailure> failures)
    {
        var first = failures[0];
        var builder = new StringBuilder(first.Message);
        var location = new List<string>();
        if (first.Page is { } page)
        {
            location.Add($"page {Number(page)}");
        }

        if (first.Line is { } line)
        {
            location.Add($"line {Number(line)}");
        }

        if (first.DataPath is { } path && !first.Message.Contains($"'{path}'", StringComparison.Ordinal))
        {
            location.Add(path);
        }

        if (location.Count != 0)
        {
            builder.Append(" (").AppendJoin(", ", location).Append(')');
        }

        if (failures.Count > 1)
        {
            builder.Append(CultureInfo.InvariantCulture, $"; and {failures.Count - 1} more");
        }

        return builder.ToString();
    }

    // Every non-empty range bound from a placeholder, with its page and the line of its block.
    private static List<ShownText> ShownPaths(LayoutReport report)
    {
        var shown = new List<ShownText>();
        foreach (var page in report.Pages)
        {
            foreach (var block in page.Blocks)
            {
                foreach (var run in block.Runs)
                {
                    foreach (var segment in run.Segments)
                    {
                        if (segment.Length > 0)
                        {
                            shown.Add(new ShownText(segment.DataPath, page.Number, block.Line));
                        }
                    }
                }
            }
        }

        return shown;
    }

    // The path itself, or a path under it ('customer' covers 'customer.name', 'lines[2]' covers 'lines[2].amount').
    private static bool Covers(string path, string dataPath) =>
        dataPath.StartsWith(path, StringComparison.OrdinalIgnoreCase) &&
        (dataPath.Length == path.Length || dataPath[path.Length] is '.' or '[');

    /// <summary>
    /// The concrete data paths of a check path in the record, as the layout report writes them (the record's JSON
    /// names, <c>[n]</c> indexes): <c>[]</c> stands for every item the record has (none when the array is missing or
    /// empty). Members the record doesn't have are kept as written, so the field is then not shown.
    /// </summary>
    internal static List<string> Expand(JsonElement record, CheckPath path)
    {
        var results = new List<string>();
        Expand(record, path.Segments, 0, new StringBuilder(), results);
        return results;
    }

    private static void Expand(JsonElement? current, IReadOnlyList<CheckPathSegment> segments, int index, StringBuilder prefix, List<string> results)
    {
        if (index == segments.Count)
        {
            results.Add(prefix.ToString());
            return;
        }

        var segment = segments[index];
        var length = prefix.Length;
        if (segment.Name is { } name)
        {
            JsonElement? next = null;
            if (current is { ValueKind: JsonValueKind.Object } element && TryGetProperty(element, name, out var property))
            {
                name = property.Name;
                next = property.Value;
            }

            if (prefix.Length != 0)
            {
                prefix.Append('.');
            }

            prefix.Append(name);
            Expand(next, segments, index + 1, prefix, results);
        }
        else if (segment.Index == CheckPathSegment.Every)
        {
            if (current is { ValueKind: JsonValueKind.Array } array)
            {
                for (var item = 0; item < array.GetArrayLength(); item++)
                {
                    prefix.Append('[').Append(item.ToString(CultureInfo.InvariantCulture)).Append(']');
                    Expand(array[item], segments, index + 1, prefix, results);
                    prefix.Length = length;
                }
            }
        }
        else
        {
            var next = current is { ValueKind: JsonValueKind.Array } array && segment.Index < array.GetArrayLength()
                ? array[segment.Index]
                : (JsonElement?)null;
            prefix.Append('[').Append(segment.Index.ToString(CultureInfo.InvariantCulture)).Append(']');
            Expand(next, segments, index + 1, prefix, results);
        }

        prefix.Length = length;
    }

    // As binding finds members: the first one whose name matches, ignoring case.
    private static bool TryGetProperty(JsonElement element, string name, out JsonProperty found)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.NameEquals(name) || property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                found = property;
                return true;
            }
        }

        found = default;
        return false;
    }

    // The first body block's line on a page (the header and footer bands have none).
    private static int? FirstLine(LayoutReport report, int pageNumber) =>
        pageNumber <= report.Pages.Count
            ? report.Pages[pageNumber - 1].Blocks.FirstOrDefault(block => block.Line is not null)?.Line
            : null;

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{Number(count)} {noun}s";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private readonly record struct ShownText(string DataPath, int Page, int? Line);
}
