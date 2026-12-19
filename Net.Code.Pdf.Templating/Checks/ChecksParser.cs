using System.Globalization;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Checks;

/// <summary>
/// Parses the front matter's <c>checks:</c> section: a list of checks, each starting with <c>- </c>, with one kind
/// (<c>pages</c>, <c>onPage</c>, <c>shown</c>, <c>noEvents</c>, <c>allFieldsShown</c>) and optionally <c>name:</c> and
/// <c>when:</c> on lines lined up under the first key. Values are written on the key's line: a scalar, a flow map
/// (<c>{ max: 1 }</c>) or a flow list (<c>[a, b]</c>). Kinds, keys and event codes are case-sensitive. Whole-line
/// <c>#</c> comments and blank lines are ignored.
/// </summary>
internal static partial class ChecksParser
{
    /// <summary>The keys of a check besides its kind.</summary>
    public static readonly string[] OptionKeys = ["name", "when"];

    /// <summary>The event codes <c>noEvents</c> takes, as the layout report writes them.</summary>
    public static readonly string[] EventCodes = [.. Enum.GetValues<LayoutEventType>().Select(LayoutReportJson.EventName)];

    /// <summary>The events <c>noEvents: all</c> means: every event but page breaks and repeated table headers.</summary>
    public static readonly LayoutEventType[] AllProblemEvents =
        [.. Enum.GetValues<LayoutEventType>().Where(type => type is not (LayoutEventType.PageBreak or LayoutEventType.HeaderRepeated))];

    public const string WhenForms = "'when: field', 'when: not field', 'when: { count: array, max: n }' or 'when: { count: array, min: n }'";

    /// <summary>The checks of the <c>checks:</c> section, from the lines under it.</summary>
    public static IReadOnlyList<TemplateCheck> Parse(
        IReadOnlyList<MarkdownTemplateParser.TemplateLine> lines,
        int sectionLine,
        string? templateName)
    {
        var entries = new List<Entry>();
        foreach (var line in lines)
        {
            var indent = 0;
            while (indent < line.Text.Length && line.Text[indent] == ' ')
            {
                indent++;
            }

            var text = line.Text[indent..].TrimEnd();
            if (text.Length != 0 && !text.StartsWith('#'))
            {
                entries.Add(new Entry(indent, text, line.LineNumber));
            }
        }

        if (entries.Count == 0)
        {
            throw Error(templateName, sectionLine,
                "The checks section has no checks; write one '- kind: ...' line per check under 'checks:', such as '- pages: { max: 1 }'.");
        }

        var items = new List<List<(string Key, string Value, int Line)>>();
        var itemIndent = entries[0].Indent;
        var keyColumn = -1;
        foreach (var entry in entries)
        {
            if (entry.Indent == itemIndent && (entry.Text == "-" || entry.Text.StartsWith("- ", StringComparison.Ordinal)))
            {
                var content = entry.Text[1..];
                var offset = content.Length - content.TrimStart(' ').Length;
                content = content.Trim();
                if (content.Length == 0)
                {
                    throw Error(templateName, entry.Line,
                        "A check starts with its kind on the '- ' line, such as '- pages: { max: 1 }'.");
                }

                keyColumn = itemIndent + 1 + offset;
                items.Add([KeyValue(content, entry.Line, templateName)]);
                continue;
            }

            if (items.Count != 0 && entry.Indent == keyColumn)
            {
                items[^1].Add(KeyValue(entry.Text.Trim(), entry.Line, templateName));
                continue;
            }

            throw Error(templateName, entry.Line, items.Count == 0
                ? $"Check line '{entry.Text.Trim()}' should start a check with '- ', such as '- pages: {{ max: 1 }}'."
                : $"Check line '{entry.Text.Trim()}' doesn't line up: start each check with '- ' and line its other keys " +
                  "up under the first one; write a value on its key's line ('pages: { max: 1 }', 'shown: [total]').");
        }

        return [.. items.Select(item => ParseCheck(item, templateName))];
    }

    private static (string Key, string Value, int Line) KeyValue(string text, int line, string? templateName)
    {
        var separator = text.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0)
        {
            throw Error(templateName, line,
                $"Check line '{text}' isn't 'key: value'; a check has one kind ({string.Join(", ", TemplateCheck.KindNames)}) " +
                "and optionally 'name:' and 'when:'.");
        }

        var key = text[..separator].Trim();
        var value = text[(separator + 1)..].Trim();
        if (value.Length == 0)
        {
            throw Error(templateName, line,
                $"Check key '{key}' has no value; write it on the same line, such as '{Example(key)}'.");
        }

        return (key, value, line);
    }

    private static TemplateCheck ParseCheck(List<(string Key, string Value, int Line)> keys, string? templateName)
    {
        var line = keys[0].Line;
        string? name = null;
        CheckCondition? when = null;
        (string Key, string Value, int Line)? kind = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in keys)
        {
            if (!seen.Add(entry.Key))
            {
                throw Error(templateName, entry.Line, $"Check key '{entry.Key}' appears twice in one check.");
            }

            switch (entry.Key)
            {
                case "name":
                    name = MarkdownTemplateParser.ParseYamlScalar(entry.Value);
                    if (name.Length == 0)
                    {
                        throw Error(templateName, entry.Line, "A check's name is empty.");
                    }

                    break;
                case "when":
                    when = ParseWhen(entry.Value, entry.Line, templateName);
                    break;
                default:
                    if (!TemplateCheck.KindNames.Contains(entry.Key, StringComparer.Ordinal))
                    {
                        throw Error(templateName, entry.Line,
                            $"Unknown check '{entry.Key}'; a check is one of {string.Join(", ", TemplateCheck.KindNames)}, " +
                            "with optionally 'name:' and 'when:'." +
                            NameSuggestion.DidYouMean(entry.Key, [.. TemplateCheck.KindNames, .. OptionKeys]));
                    }

                    if (kind is { } first)
                    {
                        throw Error(templateName, entry.Line,
                            $"A check has one kind, but this one has '{first.Key}' and '{entry.Key}'; start a new check with '- {entry.Key}: ...'.");
                    }

                    kind = entry;
                    break;
            }
        }

        if (kind is not { } found)
        {
            throw Error(templateName, line,
                $"The check has no kind; add one of {string.Join(", ", TemplateCheck.KindNames)}, such as 'pages: {{ max: 1 }}'.");
        }

        return found.Key switch
        {
            "pages" => ParsePages(name, line, when, found.Value, found.Line, templateName),
            "onPage" => ParseOnPage(name, line, when, found.Value, found.Line, templateName),
            "shown" => ParseShown(name, line, when, found.Value, found.Line, templateName),
            "noEvents" => ParseNoEvents(name, line, when, found.Value, found.Line, templateName),
            _ => ParseAllFieldsShown(name, line, when, found.Value, found.Line, templateName)
        };
    }

    private static PagesCheck ParsePages(string? name, int line, CheckCondition? when, string value, int valueLine, string? templateName)
    {
        const string forms = "'pages: { max: n }' or 'pages: { exactly: n }'";
        var map = ParseMap(value, valueLine, templateName, "pages", forms);
        RejectUnknownKeys(map, ["max", "exactly"], valueLine, templateName, "pages", forms);
        if (map.Count != 1)
        {
            throw Error(templateName, valueLine, $"pages takes one of 'max' and 'exactly': {forms}.");
        }

        var (key, number) = map[0];
        var count = ParsePositiveInteger(number, valueLine, templateName, $"pages.{key}");
        return key == "max"
            ? new PagesCheck(name, line, when, Max: count, Exactly: null)
            : new PagesCheck(name, line, when, Max: null, Exactly: count);
    }

    private static OnPageCheck ParseOnPage(string? name, int line, CheckCondition? when, string value, int valueLine, string? templateName)
    {
        const string forms = "'onPage: { field: path, page: first }' (or 'last', or a page number)";
        var map = ParseMap(value, valueLine, templateName, "onPage", forms);
        RejectUnknownKeys(map, ["field", "page"], valueLine, templateName, "onPage", forms);
        var field = map.FirstOrDefault(pair => pair.Key == "field").Value
            ?? throw Error(templateName, valueLine, $"onPage needs a 'field': {forms}.");
        var page = map.FirstOrDefault(pair => pair.Key == "page").Value
            ?? throw Error(templateName, valueLine, $"onPage needs a 'page': {forms}.");
        var pageNumber = page switch
        {
            "first" => 1,
            "last" => OnPageCheck.LastPage,
            _ => int.TryParse(page, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
                ? number
                : throw Error(templateName, valueLine, $"onPage's page is 'first', 'last' or a page number from 1, not '{page}'.")
        };
        return new OnPageCheck(name, line, when, ParsePath(field, valueLine, templateName), pageNumber);
    }

    private static ShownCheck ParseShown(string? name, int line, CheckCondition? when, string value, int valueLine, string? templateName)
    {
        var fields = ParseList(value, valueLine, templateName, "shown", "'shown: [path, ...]'");
        if (fields.Count == 0)
        {
            throw Error(templateName, valueLine, "shown names no field; write 'shown: [path, ...]'.");
        }

        return new ShownCheck(name, line, when, [.. fields.Select(field => ParsePath(field, valueLine, templateName))]);
    }

    private static NoEventsCheck ParseNoEvents(string? name, int line, CheckCondition? when, string value, int valueLine, string? templateName)
    {
        var forms = $"'noEvents: all' or a list of event codes ({string.Join(", ", EventCodes)}), such as 'noEvents: [OVERFLOW]'";
        if (MarkdownTemplateParser.ParseYamlScalar(value) == "all")
        {
            return new NoEventsCheck(name, line, when, AllProblemEvents);
        }

        var codes = ParseList(value, valueLine, templateName, "noEvents", forms);
        if (codes.Count == 0)
        {
            throw Error(templateName, valueLine, $"noEvents names no event; write {forms}.");
        }

        var events = new List<LayoutEventType>();
        foreach (var code in codes)
        {
            var index = Array.IndexOf(EventCodes, code);
            if (index < 0)
            {
                throw Error(templateName, valueLine,
                    $"Unknown event '{code}'; noEvents takes {forms}." + NameSuggestion.DidYouMean(code, [.. EventCodes, "all"]));
            }

            var type = Enum.GetValues<LayoutEventType>()[index];
            if (!events.Contains(type))
            {
                events.Add(type);
            }
        }

        return new NoEventsCheck(name, line, when, events);
    }

    private static AllFieldsShownCheck ParseAllFieldsShown(string? name, int line, CheckCondition? when, string value, int valueLine, string? templateName)
    {
        if (MarkdownTemplateParser.ParseYamlScalar(value) != "true")
        {
            throw Error(templateName, valueLine,
                $"allFieldsShown takes 'true', not '{value}'; leave the check out to not check it.");
        }

        return new AllFieldsShownCheck(name, line, when);
    }

    private static CheckCondition ParseWhen(string value, int line, string? templateName)
    {
        if (value.StartsWith('{'))
        {
            var map = ParseMap(value, line, templateName, "when", WhenForms);
            RejectUnknownKeys(map, ["count", "max", "min"], line, templateName, "when", WhenForms);
            var array = map.FirstOrDefault(pair => pair.Key == "count").Value;
            var bounds = map.Where(pair => pair.Key is "max" or "min").ToList();
            if (array is null || bounds.Count != 1)
            {
                throw Error(templateName, line, $"A count condition has 'count' and one of 'max' and 'min': {WhenForms}.");
            }

            var path = ParsePath(array, line, templateName);
            if (path.HasWildcard)
            {
                throw Error(templateName, line, $"when's count names one array, without '[]': '{array}'.");
            }

            var bound = ParseNonNegativeInteger(bounds[0].Value, line, templateName, $"when.{bounds[0].Key}");
            return bounds[0].Key == "max"
                ? new CountCondition(path, Max: bound, Min: null)
                : new CountCondition(path, Max: null, Min: bound);
        }

        var text = MarkdownTemplateParser.ParseYamlScalar(value).Trim();
        var negate = false;
        if (text.StartsWith("not ", StringComparison.Ordinal))
        {
            negate = true;
            text = text[4..].Trim();
        }
        else if (text.StartsWith('!'))
        {
            negate = true;
            text = text[1..].Trim();
        }

        if (!PathPattern().IsMatch(text) || text.Contains("[]", StringComparison.Ordinal))
        {
            throw Error(templateName, line,
                $"when '{value}' isn't a condition; when takes {WhenForms}. Values that need computing belong in the data.");
        }

        return new FieldCondition(ParsePath(text, line, templateName), negate);
    }

    /// <summary>A check path: <c>customer.name</c>, <c>lines[].amount</c>, <c>lines[0].amount</c>, <c>lines.0.amount</c>.</summary>
    internal static CheckPath ParsePath(string text, int line, string? templateName)
    {
        text = MarkdownTemplateParser.ParseYamlScalar(text).Trim();
        if (!PathPattern().IsMatch(text))
        {
            throw Error(templateName, line,
                $"'{text}' isn't a field path; write names separated by '.', with '[]' for every item of an array " +
                "('lines[].amount') or '[n]' for one item.");
        }

        var segments = new List<CheckPathSegment>();
        foreach (Match match in SegmentPattern().Matches(text))
        {
            var name = match.Groups["name"].Value;
            if (name.All(char.IsAsciiDigit))
            {
                segments.Add(CheckPathSegment.Item(int.Parse(name, CultureInfo.InvariantCulture)));
            }
            else
            {
                segments.Add(CheckPathSegment.Member(name));
            }

            foreach (Capture index in match.Groups["index"].Captures)
            {
                segments.Add(index.Value.Length == 0
                    ? CheckPathSegment.Item(CheckPathSegment.Every)
                    : CheckPathSegment.Item(int.Parse(index.Value, CultureInfo.InvariantCulture)));
            }
        }

        return new CheckPath(segments, line);
    }

    // { key: value, ... } with scalar values.
    private static List<(string Key, string Value)> ParseMap(string value, int line, string? templateName, string key, string forms)
    {
        if (!value.StartsWith('{') || !value.EndsWith('}'))
        {
            throw Error(templateName, line, $"{key} takes a map on its line: {forms}.");
        }

        var map = new List<(string Key, string Value)>();
        foreach (var item in SplitFlow(value[1..^1], line, templateName, key, forms))
        {
            var separator = item.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0)
            {
                throw Error(templateName, line, $"'{item}' in {key} isn't 'key: value': {forms}.");
            }

            var itemKey = item[..separator].Trim();
            var itemValue = MarkdownTemplateParser.ParseYamlScalar(item[(separator + 1)..]);
            if (map.Any(pair => pair.Key == itemKey))
            {
                throw Error(templateName, line, $"'{itemKey}' appears twice in {key}.");
            }

            if (itemValue.Length == 0)
            {
                throw Error(templateName, line, $"'{itemKey}' in {key} has no value: {forms}.");
            }

            map.Add((itemKey, itemValue));
        }

        return map;
    }

    // [a, b] or a single scalar.
    private static List<string> ParseList(string value, int line, string? templateName, string key, string forms)
    {
        if (value.StartsWith('{'))
        {
            throw Error(templateName, line, $"{key} takes a list, not a map: {forms}.");
        }

        if (!value.StartsWith('['))
        {
            return [MarkdownTemplateParser.ParseYamlScalar(value)];
        }

        if (!value.EndsWith(']'))
        {
            throw Error(templateName, line, $"{key}'s list isn't closed with ']': {forms}.");
        }

        return [.. SplitFlow(value[1..^1], line, templateName, key, forms).Select(MarkdownTemplateParser.ParseYamlScalar)];
    }

    // The items of a flow collection, split at commas outside quotes; nested collections are not supported.
    private static List<string> SplitFlow(string inner, int line, string? templateName, string key, string forms)
    {
        var items = new List<string>();
        var start = 0;
        char? quote = null;
        for (var i = 0; i <= inner.Length; i++)
        {
            var c = i < inner.Length ? inner[i] : ',';
            if (quote is not null)
            {
                quote = c == quote ? null : quote;
                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c is '{' or '}' or '[' or ']')
            {
                throw Error(templateName, line, $"{key} can't nest maps or lists: {forms}.");
            }
            else if (c == ',')
            {
                var item = inner[start..Math.Min(i, inner.Length)].Trim();
                if (item.Length != 0)
                {
                    items.Add(item);
                }
                else if (i < inner.Length)
                {
                    throw Error(templateName, line, $"{key} has an empty item: {forms}.");
                }

                start = i + 1;
            }
        }

        if (quote is not null)
        {
            throw Error(templateName, line, $"{key} has an unclosed quote.");
        }

        return items;
    }

    private static void RejectUnknownKeys(
        List<(string Key, string Value)> map,
        string[] known,
        int line,
        string? templateName,
        string key,
        string forms)
    {
        foreach (var (itemKey, _) in map)
        {
            if (!known.Contains(itemKey, StringComparer.Ordinal))
            {
                throw Error(templateName, line,
                    $"{key} has no '{itemKey}': {forms}." + NameSuggestion.DidYouMean(itemKey, known));
            }
        }
    }

    private static int ParsePositiveInteger(string value, int line, string? templateName, string key)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : throw Error(templateName, line, $"{key} takes a whole number from 1, not '{value}'.");
    }

    private static int ParseNonNegativeInteger(string value, int line, string? templateName, string key)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw Error(templateName, line, $"{key} takes a whole number from 0, not '{value}'.");
    }

    private static string Example(string key) => key switch
    {
        "pages" => "pages: { max: 1 }",
        "onPage" => "onPage: { field: total, page: last }",
        "shown" => "shown: [customer.name]",
        "noEvents" => "noEvents: [OVERFLOW]",
        "allFieldsShown" => "allFieldsShown: true",
        "when" => "when: { count: lines, max: 15 }",
        _ => $"{key}: value"
    };

    private static DocumentTemplateException Error(string? templateName, int line, string message) =>
        MarkdownTemplateParser.CreateParseException(templateName, line, message);

    private readonly record struct Entry(int Indent, string Text, int Line);

    [GeneratedRegex(@"^[A-Za-z0-9_-]+(\[\d*\])*(\.[A-Za-z0-9_-]+(\[\d*\])*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"(?<name>[A-Za-z0-9_-]+)(?:\[(?<index>\d*)\])*", RegexOptions.CultureInvariant)]
    private static partial Regex SegmentPattern();
}
