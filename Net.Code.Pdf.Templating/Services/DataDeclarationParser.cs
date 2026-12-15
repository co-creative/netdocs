using System.Text.RegularExpressions;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Parses the front matter's <c>data:</c> section: one field per line, nested by indentation.
/// <c>name: type</c> (or <c>type?</c>, optional) is a value; <c>name:</c> (or <c>name?:</c>) with indented fields an
/// object; <c>name[]:</c> (or <c>name[]?:</c>) with indented fields an array of objects; <c>name[]: type</c> an array
/// of values. Whole-line <c>#</c> comments and blank lines are ignored.
/// </summary>
internal static partial class DataDeclarationParser
{
    /// <summary>The fields of the <c>data:</c> section, from the lines indented under it.</summary>
    public static DataShape Parse(IReadOnlyList<MarkdownTemplateParser.TemplateLine> lines, int sectionLine, string? templateName)
    {
        var entries = new List<Entry>();
        foreach (var line in lines)
        {
            var indent = 0;
            while (indent < line.Text.Length && line.Text[indent] == ' ')
            {
                indent++;
            }

            var text = line.Text[indent..].Trim();
            if (text.Length != 0 && !text.StartsWith('#'))
            {
                entries.Add(new Entry(indent, text, line.LineNumber));
            }
        }

        if (entries.Count == 0)
        {
            throw MarkdownTemplateParser.CreateParseException(
                templateName,
                sectionLine,
                "The data section declares no fields; indent one 'name: type' line per field under 'data:'.");
        }

        var index = 0;
        var fields = ParseBlock(entries, ref index, templateName);
        if (index < entries.Count)
        {
            // A line less indented than the first field would otherwise end the section unseen.
            throw MisalignedLine(entries[index], templateName);
        }

        return new DataShape(fields, Declared: true);
    }

    private static List<DataField> ParseBlock(List<Entry> entries, ref int index, string? templateName)
    {
        var blockIndent = entries[index].Indent;
        var fields = new List<DataField>();
        while (index < entries.Count && entries[index].Indent >= blockIndent)
        {
            var entry = entries[index];
            if (entry.Indent > blockIndent)
            {
                throw MisalignedLine(entry, templateName);
            }

            var match = FieldLine().Match(entry.Text);
            if (!match.Success)
            {
                throw MarkdownTemplateParser.CreateParseException(
                    templateName,
                    entry.Line,
                    $"Malformed data field line '{entry.Text}'. Write 'name: type', 'name: type?' (optional), " +
                    "'name:' or 'name[]:' followed by indented fields (an object, an array of objects), or " +
                    "'name[]: type' (an array of values); a name has letters, digits, '_' and '-'.");
            }

            var name = match.Groups["name"].Value;
            var isArray = match.Groups["array"].Success;
            var nameOptional = match.Groups["optional"].Success;
            var type = match.Groups["type"].Value.Trim();
            if (DataField.Find(fields, name) is { } duplicate)
            {
                throw MarkdownTemplateParser.CreateParseException(
                    templateName,
                    entry.Line,
                    $"Data field '{name}' is declared twice at this level (first at line {duplicate.Line}).");
            }

            index++;
            var hasChildren = index < entries.Count && entries[index].Indent > blockIndent;
            if (type.Length == 0)
            {
                if (!hasChildren)
                {
                    throw MarkdownTemplateParser.CreateParseException(
                        templateName,
                        entry.Line,
                        $"Data field '{name}' has no type and no indented fields. Write '{name}: string' (or another type), " +
                        $"or indent its fields under '{entry.Text}'.");
                }

                var children = ParseBlock(entries, ref index, templateName);
                fields.Add(new DataField(
                    name,
                    isArray ? DataFieldKind.Array : DataFieldKind.Object,
                    nameOptional,
                    children,
                    isArray ? DataFieldKind.Object : null,
                    entry.Line));
                continue;
            }

            if (nameOptional)
            {
                throw MarkdownTemplateParser.CreateParseException(
                    templateName,
                    entry.Line,
                    $"Data field '{name}' has a type, so its '?' goes after the type: '{name}{(isArray ? "[]" : string.Empty)}: {type}?'.");
            }

            var optional = type.EndsWith('?');
            var typeName = optional ? type[..^1].TrimEnd() : type;
            if (!DataField.TryParseKind(typeName, out var kind))
            {
                throw MarkdownTemplateParser.CreateParseException(
                    templateName,
                    entry.Line,
                    $"Data field '{name}' has the unknown type '{typeName}'. Supported types: {string.Join(", ", DataField.TypeNames)}." +
                    NameSuggestion.DidYouMean(typeName, DataField.TypeNames));
            }

            if (hasChildren)
            {
                throw MarkdownTemplateParser.CreateParseException(
                    templateName,
                    entries[index].Line,
                    $"Data field '{name}' has the type '{typeName}', so it can't have indented fields; write '{name}:' " +
                    $"(or '{name}[]:') without a type for an object (or an array of objects).");
            }

            fields.Add(new DataField(
                name,
                isArray ? DataFieldKind.Array : kind,
                optional,
                [],
                isArray ? kind : null,
                entry.Line));
        }

        return fields;
    }

    // A line whose indent matches no open level: between a field's and its fields', or left of the first field's.
    private static DocumentTemplateException MisalignedLine(Entry entry, string? templateName) =>
        MarkdownTemplateParser.CreateParseException(
            templateName,
            entry.Line,
            $"Data field line '{entry.Text}' doesn't line up with the fields above it; indent the fields of one " +
            "object (or array) equally, deeper than the line that declares it.");

    private readonly record struct Entry(int Indent, string Text, int Line);

    [GeneratedRegex(@"^(?<name>[A-Za-z0-9_-]+)(?<array>\[\])?(?<optional>\?)?\s*:(?<type>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex FieldLine();
}
