using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Checks;
using Net.Code.Pdf.Templating.Diagnostics;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.LanguageService;

/// <summary>
/// Completions and diagnostics for a template editor (the playground; later a VS Code extension): internal until a
/// second consumer shapes the API. <see cref="Diagnose"/> parses the template and checks the data;
/// <see cref="Complete"/> works on the text around the cursor and never parses the whole template: field paths come
/// from the front matter's <c>data:</c> declaration, else the sample data's first record, else the shape inferred by
/// the last <see cref="Diagnose"/> whose template parsed. One instance serves one editor; it isn't thread-safe.
/// </summary>
internal sealed partial class TemplateLanguageService(TemplateOptions? options = null, IEnumerable<string>? assetNames = null)
{
    private static readonly string[] Booleans = ["true", "false"];
    private static readonly string[] Alignments = ["left", "center", "right", "justify"];
    private static readonly IReadOnlyList<string> PageSizes = LayoutEngine.PageSizeNames;
    private static readonly string[] StandardFonts = ["Helvetica", "Times", "Courier"];
    private static readonly string[] BlankLines = ["space", "collapse"];

    /// <summary>Cultures offered for <c>culture</c>; any .NET culture name works.</summary>
    private static readonly string[] Cultures =
        ["en-US", "en-GB", "nl-BE", "nl-NL", "fr-BE", "fr-FR", "de-BE", "de-DE", "de-CH", "es-ES", "it-IT", "pt-PT", "sv-SE", "da-DK", "nb-NO", "pl-PL"];

    /// <summary>Common ISO 4217 codes offered after <c>currency:</c>; any three-letter code works.</summary>
    private static readonly string[] CurrencyCodes =
        ["EUR", "USD", "GBP", "CHF", "JPY", "CNY", "SEK", "NOK", "DKK", "PLN", "CZK", "CAD", "AUD", "INR"];

    /// <summary>.NET date formats offered after <c>date:</c>.</summary>
    private static readonly string[] DateFormats =
        ["d MMMM yyyy", "dd/MM/yyyy", "dd.MM.yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "MMMM yyyy", "d", "D", "dd/MM/yyyy HH:mm"];

    private static readonly (string Name, string Detail)[] Filters =
    [
        ("number", "number[:decimals], in the culture"),
        ("currency", "currency:EUR, an ISO 4217 code"),
        ("percent", "percent[:decimals], 0.21 prints 21 %"),
        ("date", "date[:format], a .NET date format"),
        ("default", "default:\"-\" when missing or empty"),
    ];

    private static readonly Dictionary<string, string> DirectiveDetails = new(StringComparer.Ordinal)
    {
        ["paragraph"] = "a paragraph with its own style or position",
        ["image"] = "an image with a size, alignment or position",
        ["spacer"] = "vertical space",
        ["pageBreak"] = "a new page (side=right: a right-hand page)",
        ["page"] = "the page without its header, footer or page number",
        ["table"] = "a pipe table, with rows from the data",
        ["group"] = "blocks kept together on one page",
        ["columns"] = "blocks next to each other",
        ["column"] = "one of the columns of a :::columns",
        ["heading"] = "a heading with its own look or page",
        ["divider"] = "a divider with its own look",
        ["if"] = "blocks shown only when a field is true",
        ["each"] = "blocks repeated for every item of an array",
        ["toc"] = "a table of contents of the headings after it",
        ["footnotes"] = "the notes referenced so far",
    };

    private readonly TemplateOptions _options = options ?? new TemplateOptions();
    private readonly string[] _assetNames = [.. (assetNames ?? []).Order(StringComparer.Ordinal)];

    private DataShape? _lastShape;
    private (string Text, IReadOnlyList<DataField>? Fields) _sampleShape = (string.Empty, null);

    /// <summary>The snippets for the Insert menu and the completion list.</summary>
    public static IReadOnlyList<TemplateSnippet> Snippets => TemplateSnippets.All;

    /// <summary>
    /// Parses the template and reads the data: template errors (each with its line) and warnings; data that isn't JSON
    /// (at the line where it stops being valid) or isn't records; and, when the template declares its data, every
    /// record that doesn't match the declaration, at the line of the value (or of its parent object when missing).
    /// </summary>
    public IReadOnlyList<EditorDiagnostic> Diagnose(string template, string? data)
    {
        ArgumentNullException.ThrowIfNull(template);
        var diagnostics = new List<EditorDiagnostic>();

        DocumentTemplate? parsed = null;
        try
        {
            parsed = DocumentTemplate.Parse(template, _options);
            _lastShape = parsed.DataShape;
            diagnostics.AddRange(parsed.Warnings.Select(warning => EditorDiagnostic.From(warning.ToDiagnostic())));
        }
        catch (DocumentTemplateException e)
        {
            diagnostics.AddRange(e.Diagnostics.Count != 0
                ? e.Diagnostics.Select(EditorDiagnostic.From)
                : e.Errors.Distinct(StringComparer.Ordinal).Select(error =>
                {
                    var (line, message) = TemplateErrorDiagnostics.Locate(error, e.Line);
                    return new EditorDiagnostic(DiagnosticTarget.Template, line, DiagnosticSeverity.Error, EditorDiagnostic.TemplateError, message);
                }));
        }

        DiagnoseData(string.IsNullOrWhiteSpace(data) ? "[{}]" : data, parsed?.DataShape, diagnostics);
        return diagnostics;
    }

    /// <summary>
    /// The completions at <paramref name="offset"/> of <paramref name="template"/>, best first.
    /// <paramref name="requested"/>: the user asked for them (Ctrl+Space) rather than typing.
    /// </summary>
    public IReadOnlyList<TemplateCompletion> Complete(string template, int offset, string? data, bool requested = false)
    {
        ArgumentNullException.ThrowIfNull(template);
        var context = CompletionContextFinder.Find(template, offset, requested);
        var items = new List<TemplateCompletion>();
        void Add(string label, CompletionKind kind, string? detail = null, string? insert = null) =>
            items.Add(new TemplateCompletion(label, kind, detail, insert ?? label, context.From, context.To));

        switch (context.Kind)
        {
            case CompletionContextKind.FrontMatterKey:
                FrontMatterKeys(context, Add);
                if (context.Section.Count == 0)
                {
                    AddSnippets(SnippetPlacement.FrontMatter, context, items);
                }

                break;
            case CompletionContextKind.FrontMatterValue:
                foreach (var value in FrontMatterValues(template, context))
                {
                    Add(value, CompletionKind.Value);
                }

                break;
            case CompletionContextKind.DirectiveName:
                // A space only before attributes: 'footnotes' has none, so Enter after it ends the line.
                foreach (var name in MarkdownTemplateParser.DirectiveNames)
                {
                    var hasAttributes = MarkdownTemplateParser.DirectiveAttributes[name.ToLowerInvariant()].Length > 0;
                    Add(name, CompletionKind.Directive, DirectiveDetails[name], hasAttributes ? name + " " : name);
                }

                break;
            case CompletionContextKind.DirectiveAttribute:
                foreach (var attribute in MarkdownTemplateParser.DirectiveAttributes.GetValueOrDefault(context.Name!, []))
                {
                    if (!context.Attributes.Contains(attribute, StringComparer.Ordinal))
                    {
                        Add(attribute, CompletionKind.Attribute, null, attribute + "=");
                    }
                }

                break;
            case CompletionContextKind.DirectiveAttributeValue:
                foreach (var value in AttributeValues(context.Name!, context.Attribute!))
                {
                    Add(value, CompletionKind.Value);
                }

                break;
            case CompletionContextKind.Path:
                foreach (var (field, row) in Fields(template, context, data))
                {
                    Add(field.Name, CompletionKind.Field, Describe(field) + (row ? ", row" : string.Empty));
                }

                break;
            case CompletionContextKind.Filter:
                var kind = DeclaredKind(template, context, data);
                foreach (var (name, detail) in Filters.Where(filter => Suits(filter.Name, kind)))
                {
                    Add(name, CompletionKind.Filter, detail);
                }

                break;
            case CompletionContextKind.FilterArgument:
                foreach (var argument in FilterArguments(context.Name!))
                {
                    Add(argument, CompletionKind.Argument);
                }

                break;
            case CompletionContextKind.BodyLineStart:
                AddSnippets(SnippetPlacement.Body, context, items);
                break;
        }

        return items;
    }

    /// <summary>
    /// The completions at <paramref name="offset"/> of a brand file (<paramref name="brand"/>, the YAML without
    /// <c>---</c> lines): the look keys a brand file takes (<c>page</c>, <c>fonts</c>, <c>theme</c>, <c>defaults</c>,
    /// <c>culture</c>, <c>locked</c>) and their values, as in a template's front matter.
    /// </summary>
    public IReadOnlyList<TemplateCompletion> CompleteBrand(string brand, int offset, bool requested = false)
    {
        ArgumentNullException.ThrowIfNull(brand);
        const string Open = "---\n";
        var wrapped = $"{Open}{brand}\n---\n";
        var context = CompletionContextFinder.Find(wrapped, offset + Open.Length, requested);
        var topLevel = context.Kind == CompletionContextKind.FrontMatterKey && context.Section.Count == 0;

        IEnumerable<TemplateCompletion> items = Complete(wrapped, offset + Open.Length, data: null, requested)
            .Where(completion => !completion.IsSnippet)
            .Where(completion => !topLevel || MarkdownTemplateParser.BrandKeys.Contains(completion.Label, StringComparer.Ordinal));
        if (topLevel)
        {
            items = items.Append(new TemplateCompletion("locked", CompletionKind.Key, "overrides fail", "locked: ", context.From, context.To));
        }
        else if (context.Kind == CompletionContextKind.FrontMatterValue && context.Section.Count == 0 &&
            string.Equals(context.Name, "locked", StringComparison.OrdinalIgnoreCase))
        {
            items = Booleans.Select(value => new TemplateCompletion(value, CompletionKind.Value, null, value, context.From, context.To));
        }

        return [.. items.Select(completion => completion with { From = completion.From - Open.Length, To = completion.To - Open.Length })];
    }

    // ---- diagnostics ----

    private static void DiagnoseData(string data, DataShape? shape, List<EditorDiagnostic> diagnostics)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(data);
        }
        catch (JsonException e)
        {
            // The reader's own message, without its location; a trimmed app (the browser) has only a resource key.
            var detail = e.Message;
            var location = detail.IndexOf(" LineNumber:", StringComparison.Ordinal);
            detail = (location > 0 ? detail[..location] : detail).Trim();
            var line = (int)(e.LineNumber ?? 0) + 1;
            var message = string.Create(CultureInfo.InvariantCulture, $"The data stops being valid JSON at line {line}, character {(e.BytePositionInLine ?? 0) + 1}") +
                (detail.Contains(' ', StringComparison.Ordinal) ? ": " + detail : ".");
            diagnostics.Add(new EditorDiagnostic(DiagnosticTarget.Data, line, DiagnosticSeverity.Error, EditorDiagnostic.JsonError, message));
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
            {
                diagnostics.Add(new EditorDiagnostic(DiagnosticTarget.Data, 1, DiagnosticSeverity.Error, EditorDiagnostic.JsonError,
                    "Give a JSON array of records (objects), or one object."));
                return;
            }

            var records = root.ValueKind == JsonValueKind.Array
                ? root.EnumerateArray().Select((record, index) => (Record: record, Path: $"[{index.ToString(CultureInfo.InvariantCulture)}]", Number: index + 1)).ToList()
                : [(Record: root, Path: string.Empty, Number: 1)];
            JsonLineMap? lines = null;
            foreach (var (record, path, number) in records)
            {
                if (record.ValueKind != JsonValueKind.Object)
                {
                    lines ??= JsonLineMap.Build(data);
                    diagnostics.Add(new EditorDiagnostic(DiagnosticTarget.Data, lines.LineOf(path), DiagnosticSeverity.Error, EditorDiagnostic.JsonError,
                        $"Record {number} is not an object; a record must be a JSON object."));
                    continue;
                }

                if (shape is not { Declared: true })
                {
                    continue;
                }

                foreach (var problem in DataRecordValidator.Validate(shape, record))
                {
                    lines ??= JsonLineMap.Build(data);
                    diagnostics.Add(new EditorDiagnostic(
                        DiagnosticTarget.Data,
                        lines.LineOf(JsonLineMap.Join(path, problem.Path)),
                        DiagnosticSeverity.Error,
                        EditorDiagnostic.DataError,
                        string.Create(CultureInfo.InvariantCulture, $"Record {number}: {problem} (declared at template line {problem.Line}).")));
                }
            }
        }
    }

    // ---- completions ----

    private static void FrontMatterKeys(CompletionContext context, Action<string, CompletionKind, string?, string?> add)
    {
        var section = context.Section;
        if (section.Count > 0 && section[0].Equals("data", StringComparison.OrdinalIgnoreCase))
        {
            return; // field names are the template's own
        }

        if (section.Count > 0 && section[0] == "checks")
        {
            foreach (var (key, detail) in CheckKeys(section))
            {
                add(key, CompletionKind.Key, detail, key + ": ");
            }

            return;
        }

        if (section.Count > 0 && section[0].Equals("fonts", StringComparison.OrdinalIgnoreCase))
        {
            if (section.Count == 2)
            {
                foreach (var style in MarkdownTemplateParser.FontStyles)
                {
                    add(style, CompletionKind.Key, "a font file (.ttf, .otf, .woff, .woff2)", style + ": ");
                }
            }

            return;
        }

        var path = string.Join(".", section);
        if (!MarkdownTemplateParser.FrontMatterKeys.TryGetValue(path, out var keys))
        {
            return;
        }

        foreach (var key in keys)
        {
            var isSection = key is "fonts" or "data" or "checks" || MarkdownTemplateParser.FrontMatterKeys.ContainsKey(path.Length == 0 ? key : $"{path}.{key}");
            add(key, CompletionKind.Key, isSection ? "section" : null, isSection ? key + ":" : key + ": ");
        }
    }

    // A check's keys (its kind, name, when), or the keys of the flow map of one of them.
    private static IEnumerable<(string Key, string? Detail)> CheckKeys(IReadOnlyList<string> section) =>
        (section.Count == 1 ? string.Empty : section[1]) switch
        {
            "" =>
            [
                ("pages", "{ max: n } or { exactly: n }"),
                ("onPage", "{ field: path, page: first|last|n }"),
                ("shown", "[path, ...]"),
                ("noEvents", "[OVERFLOW, WIDOW, ORPHAN, ...] or all"),
                ("allFieldsShown", "true"),
                ("name", "shown in results"),
                ("when", "field, not field or { count: array, max: n }"),
            ],
            "pages" => [("max", "at most n pages"), ("exactly", "exactly n pages")],
            "onPage" => [("field", "a field path"), ("page", "first, last or a number")],
            "when" => [("count", "an array"), ("max", "at most n items"), ("min", "at least n items")],
            _ => [],
        };

    private static void AddSnippets(SnippetPlacement placement, CompletionContext context, List<TemplateCompletion> items)
    {
        foreach (var snippet in TemplateSnippets.All.Where(snippet => snippet.Placement == placement))
        {
            items.Add(new TemplateCompletion(snippet.Label, CompletionKind.Snippet, snippet.Description, snippet.Text, context.From, context.To));
        }
    }

    private IEnumerable<string> FrontMatterValues(string template, CompletionContext context)
    {
        var section = context.Section;
        if (section.Count > 0 && section[0].Equals("data", StringComparison.OrdinalIgnoreCase))
        {
            return DataField.TypeNames;
        }

        if (section.Count > 0 && section[0] == "checks")
        {
            return (section.Count == 1 ? string.Empty : section[1], context.Name) switch
            {
                ("", "allFieldsShown") => Booleans[..1],
                ("", "noEvents") => ["all", "[OVERFLOW]"],
                ("noEvents", _) => ChecksParser.EventCodes,
                ("onPage", "page") => ["first", "last"],
                _ => [],
            };
        }

        if (section.Count == 2 && section[0].Equals("fonts", StringComparison.OrdinalIgnoreCase))
        {
            return _assetNames.Where(FontRegistry.IsFontFileName);
        }

        var key = string.Join(".", section.Append(context.Name!)).ToLowerInvariant();
        return key switch
        {
            "brand" => _assetNames.Where(name =>
                name.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)),
            "culture" => Cultures,
            "conformance" => PdfConformanceNames.AcceptedNames.Split(", "),
            "accessibility" => PdfAccessibilityNames.AcceptedNames.Split(", "),
            "tagged" => Booleans,
            "outline" => [.. Booleans, "1", "2", "3", "4", "5"],
            "page.size" => PageSizes,
            "markdown.breaks" => Booleans,
            "page.facingpages" => Booleans,
            "page.footnotes" => MarkdownTemplateParser.FootnotePlaces,
            "markdown.blanklines" => BlankLines,
            "theme.fontname" or "theme.codefontname" => [.. DeclaredFontFamilies(template), .. StandardFonts],
            "theme.fallbackfonts" => DeclaredFontFamilies(template),
            "theme.evenspacing" or "theme.ligatures" or "theme.kernstandardfonts" => Booleans,
            "theme.hyphenate" => [.. Booleans, .. HyphenationLanguages.Names],
            _ when key.StartsWith("styles.", StringComparison.Ordinal) && key.EndsWith(".fontname", StringComparison.Ordinal) =>
                [.. DeclaredFontFamilies(template), .. StandardFonts],
            _ when key.StartsWith("styles.", StringComparison.Ordinal) && key.EndsWith(".alignment", StringComparison.Ordinal) => Alignments,
            _ when key.StartsWith("styles.", StringComparison.Ordinal) && key.EndsWith(".hyphenate", StringComparison.Ordinal) =>
                [.. Booleans, .. HyphenationLanguages.Names],
            _ when key.StartsWith("styles.", StringComparison.Ordinal) && key.EndsWith(".pagebreakbefore", StringComparison.Ordinal) => MarkdownTemplateParser.PageBreakBeforeValues,
            _ when key.StartsWith("styles.", StringComparison.Ordinal) && key[(key.LastIndexOf('.') + 1)..] is "keeptogether" or "keepwithnext" or "evenspacing" or "header" or "footer" or "pagenumber" => Booleans,
            "styles.quote.border" => MarkdownTemplateParser.QuoteBorders,
            _ when key.StartsWith("styles.", StringComparison.Ordinal) && (key.EndsWith(".bold", StringComparison.Ordinal) || key.EndsWith(".italic", StringComparison.Ordinal)) => Booleans,
            _ => [],
        };
    }

    // The font family names under 'fonts:' in the front matter.
    private static IEnumerable<string> DeclaredFontFamilies(string template)
    {
        var lines = TemplateText.Lines(template);
        var end = Math.Min(TemplateText.FrontMatterEnd(lines), lines.Count);
        var inFonts = false;
        var familyIndent = -1;
        for (var i = 1; i < end; i++)
        {
            var text = lines[i];
            var trimmed = text.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            var indent = text.Length - text.TrimStart(' ').Length;
            if (indent == 0)
            {
                inFonts = trimmed.Equals("fonts:", StringComparison.OrdinalIgnoreCase);
                familyIndent = -1;
                continue;
            }

            if (inFonts && trimmed.EndsWith(':') && (familyIndent < 0 || indent == familyIndent))
            {
                familyIndent = indent;
                yield return trimmed[..^1].Trim().Trim('"', '\'');
            }
        }
    }

    private IEnumerable<string> AttributeValues(string directive, string attribute) => attribute switch
    {
        "borders" when directive == "table" => MarkdownTemplateParser.TableBorderValues,
        "zebra" or "splitRows" or "evenSpacing" or "header" or "border" or "bold" or "italic" or "keepAspectRatio" or "footer" or "pageNumber" or "keepTogether" or "keepWithNext" or "atPageTop" => Booleans,
        "float" => MarkdownTemplateParser.FloatValues,
        "pageBreakBefore" => MarkdownTemplateParser.PageBreakBeforeValues,
        "level" => ["1", "2", "3", "4", "5", "6"],
        "side" when directive == "pageBreak" => MarkdownTemplateParser.PageSides,
        "alignment" when directive == "columns" => MarkdownTemplateParser.ColumnAlignments,
        "alignment" => Alignments,
        "pages" => MarkdownTemplateParser.PagesValues,
        "path" => _assetNames.Where(name =>
            name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)),
        _ => [],
    };

    // The declared type of the field a filter formats; null without a declaration (a sample's types are only a guess).
    private DataFieldKind? DeclaredKind(string template, CompletionContext context, string? data) =>
        context.Segments.Count == 0 || DeclaredFields(template) is null
            ? null
            : Fields(template, context with { Segments = [.. context.Segments.SkipLast(1)] }, data)
                .Where(field => field.Field.Name.Equals(context.Segments[^1], StringComparison.OrdinalIgnoreCase))
                .Select(field => (DataFieldKind?)field.Field.Kind)
                .FirstOrDefault();

    // As DataShapeChecker accepts a filter on a declared field.
    private static bool Suits(string filter, DataFieldKind? kind) => filter switch
    {
        _ when kind is null or DataFieldKind.Any => true,
        "number" or "currency" or "percent" => kind is DataFieldKind.Number or DataFieldKind.Integer,
        "date" => kind is DataFieldKind.Date or DataFieldKind.DateTime,
        _ => true,
    };

    private static IEnumerable<string> FilterArguments(string filter) => filter switch
    {
        "currency" => CurrencyCodes,
        "date" => DateFormats,
        "number" or "percent" => ["0", "1", "2"],
        "default" => ["\"-\"", "\"\""],
        _ => [],
    };

    // The fields at the path being typed: inside a data-driven table's row or a :::each, the item's fields first, then
    // those of the items around it, then the record's.
    private IEnumerable<(DataField Field, bool Row)> Fields(string template, CompletionContext context, string? data)
    {
        var root = RecordFields(template, data);
        var segments = context.Segments;
        if (segments.Count > 0 && segments[0] == "record")
        {
            return Children(root, segments.Skip(1)).Select(field => (field, false));
        }

        // Innermost first; the record last.
        var scopes = new List<(IReadOnlyList<DataField> Fields, bool Row)> { (root, false) };
        foreach (var path in ItemScopes(template, context.Line))
        {
            if (Resolve(scopes, path.Split('.')) is { } items)
            {
                scopes.Insert(0, (items, true));
            }
        }

        if (segments.Count == 0)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            return scopes.SelectMany(scope => scope.Fields.Where(field => names.Add(field.Name)).Select(field => (field, scope.Row)));
        }

        // A path is looked up in the innermost item that has its first field, else in the record.
        var (fields, row) = scopes.FirstOrDefault(scope => DataField.Find(scope.Fields, segments[0]) is not null, scopes[^1]);
        return Children(fields, segments).Select(field => (field, row));
    }

    // The item fields of an array path, looked up as a placeholder is: in the innermost scope that has its first field.
    private static IReadOnlyList<DataField>? Resolve(List<(IReadOnlyList<DataField> Fields, bool Row)> scopes, string[] path)
    {
        var (fields, _) = scopes.FirstOrDefault(scope => DataField.Find(scope.Fields, path[0]) is not null, scopes[^1]);
        return ItemFields(Children(fields, path.SkipLast(1)), path[^1]);
    }

    // The record's fields: declared in the front matter, else from the sample data's first record, else inferred by the
    // last template that parsed.
    private IReadOnlyList<DataField> RecordFields(string template, string? data)
    {
        if (DeclaredFields(template) is { } declared)
        {
            return declared;
        }

        if (SampleFields(data) is { Count: > 0 } sample)
        {
            return sample;
        }

        return _lastShape?.Fields ?? [];
    }

    private IReadOnlyList<DataField>? DeclaredFields(string template)
    {
        var lines = TemplateText.Lines(template);
        var end = Math.Min(TemplateText.FrontMatterEnd(lines), lines.Count);
        for (var i = 1; i < end; i++)
        {
            if (!MarkdownTemplateParser.IsDataSection(lines[i]) || lines[i].StartsWith(' '))
            {
                continue;
            }

            var sectionLine = i + 1;
            var section = new List<MarkdownTemplateParser.TemplateLine>();
            while (i + 1 < end && (string.IsNullOrWhiteSpace(lines[i + 1]) || lines[i + 1][0] is ' ' or '#'))
            {
                i++;
                section.Add(new MarkdownTemplateParser.TemplateLine(lines[i], i + 1));
            }

            try
            {
                return DataDeclarationParser.Parse(section, sectionLine, null).Fields;
            }
            catch (DocumentTemplateException)
            {
                // Being typed: the last declaration that parsed, if the last template had one.
                return _lastShape is { Declared: true } last ? last.Fields : null;
            }
        }

        return null;
    }

    private IReadOnlyList<DataField>? SampleFields(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            return null;
        }

        if (_sampleShape.Text != data)
        {
            IReadOnlyList<DataField>? fields = null;
            try
            {
                using var document = JsonDocument.Parse(data);
                var root = document.RootElement;
                var record = root.ValueKind == JsonValueKind.Array
                    ? root.EnumerateArray().FirstOrDefault(element => element.ValueKind == JsonValueKind.Object)
                    : root;
                fields = record.ValueKind == JsonValueKind.Object ? FieldsOf(record) : null;
            }
            catch (JsonException)
            {
            }

            _sampleShape = (data, fields);
        }

        return _sampleShape.Fields;
    }

    private static List<DataField> FieldsOf(JsonElement record) =>
        [.. record.EnumerateObject().Select(property => FieldOf(property.Name, property.Value))];

    private static DataField FieldOf(string name, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                return new DataField(name, DataFieldKind.Object, false, FieldsOf(value), null, 0);
            case JsonValueKind.Array:
                var first = value.EnumerateArray().FirstOrDefault();
                var item = first.ValueKind == JsonValueKind.Undefined ? null : FieldOf(name, first);
                return new DataField(name, DataFieldKind.Array, false, item?.Kind == DataFieldKind.Object ? item.Children : [], item?.Kind ?? DataFieldKind.Any, 0);
            default:
                var kind = value.ValueKind switch
                {
                    JsonValueKind.String => DataFieldKind.String,
                    JsonValueKind.Number => DataFieldKind.Number,
                    JsonValueKind.True or JsonValueKind.False => DataFieldKind.Boolean,
                    _ => DataFieldKind.Any,
                };
                return new DataField(name, kind, value.ValueKind == JsonValueKind.Null, [], null, 0);
        }
    }

    // The array paths of the :::each and :::table rowsFrom blocks the line (0-based) is inside of, outermost first.
    // Scans the directive lines above it: a bare ':::' closes the next opener up, an opener left over encloses it.
    private static IEnumerable<string> ItemScopes(string template, int line)
    {
        var lines = TemplateText.Lines(template);
        var paths = new List<string>();
        var closed = 0;
        for (var i = Math.Min(line, lines.Count) - 1; i >= 0; i--)
        {
            var text = lines[i].TrimEnd();
            if (!text.StartsWith(":::", StringComparison.Ordinal))
            {
                continue;
            }

            if (text.Length == 3)
            {
                closed++;
            }
            else if (closed > 0)
            {
                closed--;
            }
            else if (ItemScope().Match(text) is { Success: true } match)
            {
                paths.Add(match.Groups["path"].Value);
            }
        }

        paths.Reverse();
        return paths;
    }

    [GeneratedRegex(@"^:::(?:table\b.*?\browsFrom|each\b.*?\bfrom)=[""']?(?<path>[A-Za-z0-9_.\-]+)")]
    private static partial Regex ItemScope();

    // The fields below a path: objects give their fields, an array of objects its items' fields after an index.
    private static IReadOnlyList<DataField> Children(IReadOnlyList<DataField> fields, IEnumerable<string> segments)
    {
        var current = fields;
        DataField? array = null;
        foreach (var segment in segments)
        {
            if (array is not null)
            {
                if (!segment.All(char.IsAsciiDigit) || array.ItemKind != DataFieldKind.Object)
                {
                    return [];
                }

                current = array.Children;
                array = null;
                continue;
            }

            var field = DataField.Find(current, segment);
            switch (field?.Kind)
            {
                case DataFieldKind.Object:
                    current = field.Children;
                    break;
                case DataFieldKind.Array:
                    array = field;
                    current = [];
                    break;
                default:
                    return [];
            }
        }

        return current;
    }

    private static IReadOnlyList<DataField>? ItemFields(IReadOnlyList<DataField> fields, string name) =>
        DataField.Find(fields, name) is { Kind: DataFieldKind.Array, ItemKind: DataFieldKind.Object } array ? array.Children : null;

    private static string Describe(DataField field)
    {
        var type = field.Kind switch
        {
            DataFieldKind.Object => "object",
            DataFieldKind.Array => field.ItemKind is { } item and not DataFieldKind.Object ? $"{DataField.NameOf(item)}[]" : "array",
            _ => DataField.NameOf(field.Kind),
        };
        return field.Optional ? type + "?" : type;
    }
}
