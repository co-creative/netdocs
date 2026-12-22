using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Checks;
using Net.Code.Pdf.Templating.Diagnostics;
using Net.Code.Pdf.Templating.LanguageService;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Mcp;

/// <summary>A tool of the MCP server: its name, description, JSON input schema and handler.</summary>
internal sealed record McpToolDefinition(
    string Name,
    string Description,
    string InputSchema,
    bool ReadOnly,
    Func<ToolArguments, CancellationToken, string> Run)
{
    /// <summary>The names of the arguments in the schema.</summary>
    public IReadOnlyList<string> Arguments { get; } =
        [.. JsonNode.Parse(InputSchema)!["properties"]!.AsObject().Select(property => property.Key)];
}

/// <summary>A tool's result: JSON text, and whether it is an error (a template, data, argument or path problem).</summary>
internal sealed record McpToolOutcome(string Json, bool IsError);

/// <summary>
/// The tools of <c>netpdf mcp</c>, each mirroring a CLI command over the same library calls (the CLI's
/// <see cref="TemplateRenderService"/> on a <see cref="ConfinedFileSystem"/>), with JSON in and out. Where the CLI
/// prints JSON (<c>validate --format json</c>, <c>schema</c>, <c>cases</c>, <c>layout</c>, <c>check --format json</c>)
/// the tool returns the same text. Templates come as text (<c>template</c>) or a path (<c>templatePath</c>), data as
/// JSON (<c>data</c>) or a path (<c>dataPath</c>); paths are relative to the root and refused outside it. Only
/// <c>render</c> writes, and only when the server allows writing.
/// </summary>
internal sealed class NetPdfTools
{
    /// <summary>The template name used for template text given without a path: <c>template.md</c> in the root.</summary>
    public const string DefaultTemplateName = "template.md";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly McpRoot _root;
    private readonly ConfinedFileSystem _fileSystem;
    private readonly ITemplateRenderService _service;

    public NetPdfTools(McpRoot root, bool allowWrite)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
        _fileSystem = new ConfinedFileSystem(root, allowWrite);
        _service = new TemplateRenderService(_fileSystem);
        Tools =
        [
            new("validate",
                "Validate a template (and optionally data against it): errors and warnings with their exact ranges and fixes, as 'template validate --format json' prints them.",
                Schema(Template, Data, Conformance, Accessibility, Assets),
                ReadOnly: true,
                Validate),
            new("explain",
                "How the template's body was read: one entry per block (line, nesting depth, kind, detail, warning codes), and the warnings.",
                Schema(Template),
                ReadOnly: true,
                Explain),
            new("fix",
                "Apply the template's safe fixes (and with includeUnsafe the first fix of each diagnostic that has only unsafe ones) to the text and return the new text, the fixes applied and the diagnostics left. Writes no file, also for a templatePath.",
                Schema(Template, ("includeUnsafe", """{"type":"boolean","description":"Also apply the first fix of each diagnostic that has only unsafe fixes."}""")),
                ReadOnly: true,
                Fix),
            new("schema",
                "The JSON Schema of the template's data: of the data file (a JSON array of records), or with record: true of one record.",
                Schema(Template, ("record", """{"type":"boolean","description":"The schema of one record instead of the data file."}""")),
                ReadOnly: true,
                SchemaTool),
            new("cases",
                "Edge-case records generated from the template's data shape (long, empty and non-ASCII strings, empty and many items, missing fields, extreme numbers and dates), one variation per record, named in '$case'.",
                Schema(
                    Template,
                    ("sample", """{"type":["array","string"],"description":"Sample data (a JSON array of records, or its JSON text); its first record is the base of every case."}"""),
                    ("samplePath", """{"type":"string","description":"Sample data file, relative to the root; instead of sample."}"""),
                    ("many", """{"type":"integer","minimum":2,"description":"The number of items in the 'many items' cases (default 200)."}"""),
                    ("case", """{"type":"string","description":"Only the case of this name, such as 'long customer.name' (still an array)."}""")),
                ReadOnly: true,
                Cases),
            new("layout",
                "The layout report (JSON) of one record, laid out without writing a PDF: pages, blocks with positions, and events (overflow, page breaks, repeated headers, widows, orphans). With case, of that edge case. Use pages and eventsOnly to keep it small.",
                Schema(
                    Template,
                    Data,
                    ("record", """{"type":"integer","minimum":1,"description":"The record to lay out, counted from 1 (default 1), as check, snapshot, review and error messages count."}"""),
                    ("case", """{"type":"string","description":"Lay out the edge case of this name, as check with cases: true reports it, instead of a record; the data is then optional, and its first record the case's base."}"""),
                    ("pages", """{"type":"array","items":{"type":"integer","minimum":1},"description":"Only these page numbers (1-based), in pages and events."}"""),
                    ("eventsOnly", """{"type":"boolean","description":"Leave out the pages and their blocks; keep the events."}"""),
                    Conformance,
                    Assets),
                ReadOnly: true,
                Layout),
            new("check",
                "Run the template's checks (front matter 'checks:') on every record, or with cases: true on its edge cases, without writing a PDF; the results as 'template check --format json' prints them. Use failuresOnly with cases: a template has many of them.",
                Schema(
                    Template,
                    Data,
                    ("cases", """{"type":"boolean","description":"Check the template's edge cases instead of the data; the data's first record, when given, is their base."}"""),
                    ("failuresOnly", """{"type":"boolean","description":"Only the records or cases that fail, with their failed checks; the summary still counts everything."}"""),
                    Conformance,
                    Assets),
                ReadOnly: true,
                Check),
            new("render",
                "Render a PDF per record to output (a file for one record, a folder for several), all or nothing. Needs a server started with --allow-write; never overwrites a file unless force is true.",
                Schema(
                    ["output"],
                    Template,
                    Data,
                    ("output", """{"type":"string","description":"The PDF file (one record) or folder (several records), relative to the root."}"""),
                    ("name", """{"type":"string","description":"File name pattern with fields of the record, such as invoice-{invoiceNo}.pdf. Required for several records."}"""),
                    ("force", """{"type":"boolean","description":"Overwrite existing files."}"""),
                    ("check", """{"type":"boolean","description":"Render only when every record passes the template's checks."}"""),
                    Conformance,
                    ("tagged", """{"type":"boolean","description":"Tag the PDFs (structure tree, artifacts); overrides the template's 'tagged:'."}"""),
                    Accessibility,
                    Assets),
                ReadOnly: false,
                Render),
            new("snapshot",
                "Render every record's pages (or with cases: true the edge cases' pages) as SVG and compare them with the approved pages in the approved folder, in memory: the state of every page and the received SVG of each changed or added page. Writes no file and never approves; a person approves with 'netpdf template snapshot --approve'.",
                Schema(
                    ["approved"],
                    Template,
                    Data,
                    ("approved", """{"type":"string","description":"The folder of approved pages, relative to the root."}"""),
                    ("name", """{"type":"string","description":"Page name pattern with fields of the record, such as invoice-{invoiceNo} (default: the template's file name, numbered when there are several records)."}"""),
                    ("cases", """{"type":"boolean","description":"Snapshot the template's edge cases, each named after its case."}"""),
                    ("statesOnly", """{"type":"boolean","description":"Leave out the received SVGs; keep every page's state."}"""),
                    Conformance,
                    Assets),
                ReadOnly: true,
                Snapshot),
            new("snippets",
                "The snippet catalogue: pieces of template (front matter sections, directives, tables, checks) with ${1:placeholder} stops.",
                Schema(),
                ReadOnly: true,
                Snippets),
            new("complete",
                "The completions at a position of the template text (front matter keys and values, directives, attributes, fields, filters, snippets), best first. For a brand file (templatePath ending in .yml or .yaml), the look keys it takes (page, fonts, theme, defaults, culture, locked) and their values.",
                Schema(
                    Template,
                    ("line", """{"type":"integer","minimum":1,"description":"The 1-based line of the position."}"""),
                    ("column", """{"type":"integer","minimum":1,"description":"The 1-based column of the position (in UTF-16 code units)."}"""),
                    ("offset", """{"type":"integer","minimum":0,"description":"The position as an offset in the text; instead of line and column."}"""),
                    ("data", """{"type":["array","string"],"description":"Sample data (a JSON array of records, or its JSON text), for field names when the template declares none. Give this or dataPath."}""")),
                ReadOnly: true,
                Complete),
            new("review",
                "Read a person's review from the playground (review.json): the comments pinned to boxes on the pages, each with its page, box, template lines, data paths and text, and the number of the reviewed 'record', as the layout tool takes it. With a template, each comment's 'source' holds the text of its lines now (null for a line past the end). Changes nothing. The file looks like " + ReviewDocument.Example + ": 'record' and 'page' count from 1, 'box' is in points, 'lines' lists every template line (not a range), and 'sample' is the name of the playground's sample, or null.",
                Schema(
                    ("review", """{"type":["object","string"],"description":"The review: the JSON of review.json (or its text). Give this or reviewPath."}"""),
                    ("reviewPath", """{"type":"string","description":"The review file (review.json), relative to the root."}"""),
                    Template),
                ReadOnly: true,
                Review),
        ];
    }

    public IReadOnlyList<McpToolDefinition> Tools { get; }

    /// <summary>
    /// Runs the tool <paramref name="name"/>. Every problem with the template, the data, an argument or a path is an
    /// error result with its message (and the template's diagnostics, when it has them); an unknown tool throws
    /// <see cref="KeyNotFoundException"/>.
    /// </summary>
    public McpToolOutcome Call(string name, IDictionary<string, JsonElement>? arguments, CancellationToken cancellationToken)
    {
        var tool = Tools.FirstOrDefault(tool => tool.Name == name)
            ?? throw new KeyNotFoundException($"Unknown tool '{name}'.");
        try
        {
            var toolArguments = new ToolArguments(arguments);
            toolArguments.RequireKnown(tool.Arguments);
            return new McpToolOutcome(NameInlineTemplate(tool.Run(toolArguments, cancellationToken)), IsError: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new McpToolOutcome(NameInlineTemplate(Error(ex)), IsError: true);
        }
    }

    // Messages name the template by its full path; text without a path has a made-up one, so give only its name.
    private string NameInlineTemplate(string json)
    {
        var path = Path.Combine(_root.FullPath, DefaultTemplateName);
        return File.Exists(path)
            ? json
            : json.Replace(JsonEncodedText.Encode(path, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString(), DefaultTemplateName, StringComparison.Ordinal);
    }

    private string Validate(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var report = _service.Validate(new TemplateValidationOptions(
            template.Content,
            template.Name,
            LoadData(arguments, "data", "dataPath", required: false),
            ParseConformance(arguments),
            AssetRoot(arguments),
            ParseAccessibility(arguments)));
        return TemplateDiagnosticsJson.Write(Path.GetFileName(template.Name), report.IsValid, report.Diagnostics);
    }

    private string Explain(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var explanation = _service.Explain(template.Content, template.Name);
        var outline = new JsonArray();
        foreach (var entry in explanation.Outline)
        {
            outline.Add(new JsonObject
            {
                ["line"] = entry.Line,
                ["depth"] = entry.Depth,
                ["kind"] = entry.Kind,
                ["detail"] = entry.Detail,
                ["warnings"] = new JsonArray([.. entry.WarningCodes.Select(code => (JsonNode)JsonValue.Create(code))]),
            });
        }

        var effective = new JsonArray();
        foreach (var value in explanation.Effective)
        {
            effective.Add(new JsonObject
            {
                ["key"] = value.Key,
                ["value"] = value.Value,
                ["source"] = EffectiveLook.Describe(value, explanation.Brand),
            });
        }

        return Write(new JsonObject
        {
            ["template"] = Path.GetFileName(template.Name),
            ["brand"] = explanation.Brand?.Path,
            ["effective"] = effective,
            ["outline"] = outline,
            ["warnings"] = DiagnosticsArray(template.Name, explanation.Warnings.Select(warning => warning.ToDiagnostic()).ToList()),
        });
    }

    private string Fix(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var result = _service.Fix(template.Content, template.Name, arguments.Bool("includeUnsafe"));
        var applied = new JsonArray();
        foreach (var fix in result.Applied)
        {
            applied.Add(new JsonObject
            {
                ["round"] = fix.Round,
                ["code"] = fix.Diagnostic.Code,
                ["message"] = fix.Diagnostic.Message,
                ["title"] = fix.Fix.Title,
                ["safe"] = fix.Fix.Safe,
                ["edits"] = new JsonArray([.. fix.Fix.Edits.Select(edit => (JsonNode)new JsonObject
                {
                    ["range"] = new JsonObject
                    {
                        ["line"] = edit.Line,
                        ["column"] = edit.Column,
                        ["endLine"] = edit.EndLine,
                        ["endColumn"] = edit.EndColumn,
                    },
                    ["newText"] = edit.NewText,
                })]),
            });
        }

        return Write(new JsonObject
        {
            ["template"] = Path.GetFileName(template.Name),
            ["changed"] = result.Changed,
            ["applied"] = applied,
            ["valid"] = result.Diagnostics.All(diagnostic => diagnostic.Severity != TemplateDiagnosticSeverity.Error),
            ["diagnostics"] = DiagnosticsArray(template.Name, result.Diagnostics),
            ["text"] = result.Text,
        });
    }

    private string SchemaTool(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        return _service.Schema(template.Content, template.Name, arguments.Bool("record"));
    }

    private string Cases(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var many = arguments.Int("many") ?? EdgeCaseOptions.DefaultManyItems;
        if (many < 2)
        {
            throw new ToolArgumentException(string.Create(CultureInfo.InvariantCulture, $"'many' must be at least 2, not {many}."));
        }

        var json = _service.Cases(
            template.Content,
            template.Name,
            LoadData(arguments, "sample", "samplePath", required: false),
            new EdgeCaseOptions { ManyItems = many });
        if (arguments.String("case") is not { } name)
        {
            return json;
        }

        var records = JsonNode.Parse(json)!.AsArray();
        var names = records.Select(record => record![EdgeCaseGenerator.CaseField]!.GetValue<string>()).ToList();
        return Write(new JsonArray(records[TemplateRenderService.CaseIndex(names, name)]!.DeepClone()));
    }

    private string Layout(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var edgeCase = arguments.String("case");
        if (edgeCase is not null && arguments.Raw("record") is not null)
        {
            throw new ToolArgumentException("Give 'record' or 'case', not both.");
        }

        var report = _service.Layout(
            new LayoutOptions(
                template.Content,
                template.Name,
                LoadData(arguments, "data", "dataPath", required: edgeCase is null),
                arguments.Int("record") ?? 1,
                ParseConformance(arguments),
                AssetRoot(arguments),
                edgeCase),
            cancellationToken);
        var json = report.ToJson();
        var pages = arguments.Ints("pages");
        var eventsOnly = arguments.Bool("eventsOnly");
        return FilterLayout(json, edgeCase is null ? arguments.Int("record") ?? 1 : null, edgeCase, pages, eventsOnly);
    }

    private string Check(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var cases = arguments.Bool("cases");
        var reports = _service.Check(
            new CheckOptions(
                template.Content,
                template.Name,
                LoadData(arguments, "data", "dataPath", required: !cases),
                ParseConformance(arguments),
                AssetRoot(arguments),
                cases),
            cancellationToken);
        return CheckReportJson.WriteBatch(Path.GetFileName(template.Name), reports, arguments.Bool("failuresOnly"));
    }

    private string Render(ToolArguments arguments, CancellationToken cancellationToken)
    {
        if (!_fileSystem.AllowWrite)
        {
            throw new UnauthorizedAccessException(McpMessages.WritingDisabled);
        }

        var template = LoadTemplate(arguments);
        var result = _service.Render(
            new RenderOptions(
                template.Content,
                template.Name,
                LoadData(arguments, "data", "dataPath", required: true)!.Value,
                _root.Resolve(arguments.RequiredString("output"), "output"),
                arguments.String("name"),
                arguments.Bool("force"),
                ParseConformance(arguments),
                AssetRoot(arguments),
                ReportPath: null,
                arguments.Bool("check"),
                arguments.Raw("tagged") is null ? null : arguments.Bool("tagged"),
                ParseAccessibility(arguments)),
            cancellationToken);
        return Write(new JsonObject
        {
            ["template"] = Path.GetFileName(template.Name),
            ["files"] = new JsonArray([.. result.WrittenFiles.Select(file => (JsonNode)JsonValue.Create(file))]),
            ["warnings"] = DiagnosticsArray(template.Name, result.Warnings.Select(warning => warning.ToDiagnostic()).ToList()),
        });
    }

    private string Snapshot(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var cases = arguments.Bool("cases");
        var result = _service.Snapshot(
            new SnapshotOptions(
                template.Content,
                template.Name,
                LoadData(arguments, "data", "dataPath", required: !cases),
                _root.Resolve(arguments.RequiredString("approved"), "approved"),
                arguments.String("name"),
                Approve: false,
                ParseConformance(arguments),
                AssetRoot(arguments),
                cases,
                CompareOnly: true),
            cancellationToken);

        var statesOnly = arguments.Bool("statesOnly");
        int Count(SnapshotState state) => result.Pages.Count(page => page.State == state);
        var pages = new JsonArray();
        foreach (var page in result.Pages)
        {
            pages.Add(new JsonObject
            {
                ["file"] = page.FileName,
                ["state"] = StateName(page.State),
                ["record"] = page.Record + 1,
                ["case"] = page.Case,
                ["page"] = page.Page,
            });
            if (!statesOnly)
            {
                pages[^1]!["received"] = page.Received;
            }
        }

        return Write(new JsonObject
        {
            ["template"] = Path.GetFileName(template.Name),
            ["approved"] = result.ApprovedDirectory,
            ["pages"] = pages,
            ["caseErrors"] = new JsonArray([.. result.CaseErrors.Select(error => (JsonNode)new JsonObject
            {
                ["record"] = error.Record + 1,
                ["case"] = error.Case,
                ["error"] = error.Error,
            })]),
            ["summary"] = new JsonObject
            {
                ["pages"] = result.Pages.Count,
                ["unchanged"] = Count(SnapshotState.Unchanged),
                ["changed"] = Count(SnapshotState.Changed),
                ["added"] = Count(SnapshotState.Added),
                ["removed"] = Count(SnapshotState.Removed),
                ["caseErrors"] = result.CaseErrors.Count,
            },
        });
    }

    private string Snippets(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var snippets = new JsonArray();
        foreach (var snippet in TemplateLanguageService.Snippets)
        {
            snippets.Add(new JsonObject
            {
                ["name"] = snippet.Name,
                ["label"] = snippet.Label,
                ["description"] = snippet.Description,
                ["placement"] = snippet.Placement == SnippetPlacement.FrontMatter ? "frontMatter" : "body",
                ["text"] = snippet.Text,
            });
        }

        return Write(new JsonObject { ["snippets"] = snippets });
    }

    private string Complete(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var template = LoadTemplate(arguments);
        var offset = Offset(template.Content, arguments);
        var dataPath = arguments.String("dataPath");
        var data = arguments.Raw("data") switch
        {
            null => dataPath is null ? null : ReadText(_root.Resolve(dataPath, "dataPath"), dataPath),
            _ when dataPath is not null => throw new ToolArgumentException("Give 'data' or 'dataPath', not both."),
            { ValueKind: JsonValueKind.String } text => text.GetString(),
            { } value => value.GetRawText(),
        };
        var service = new TemplateLanguageService();
        var isBrand = Path.GetExtension(template.Name) is { } extension &&
            (extension.Equals(".yml", StringComparison.OrdinalIgnoreCase) || extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase));
        if (isBrand && data is not null)
        {
            throw new ToolArgumentException("A brand file has no data: leave out 'data' and 'dataPath'.");
        }

        var completions = new JsonArray();
        foreach (var completion in isBrand
            ? service.CompleteBrand(template.Content, offset, requested: true)
            : service.Complete(template.Content, offset, data, requested: true))
        {
            completions.Add(new JsonObject
            {
                ["label"] = completion.Label,
                ["kind"] = JsonNamingPolicy.CamelCase.ConvertName(completion.Kind.ToString()),
                ["detail"] = completion.Detail,
                ["insert"] = completion.Insert,
                ["from"] = completion.From,
                ["to"] = completion.To,
            });
        }

        return Write(new JsonObject { ["offset"] = offset, ["completions"] = completions });
    }

    private string Review(ToolArguments arguments, CancellationToken cancellationToken)
    {
        var review = ReviewDocument.Read(LoadData(arguments, "review", "reviewPath", required: false)
            ?? throw new ToolArgumentException("Give the review as JSON ('review') or as a path ('reviewPath')."));
        var lines = arguments.Raw("template") is null && arguments.Raw("templatePath") is null
            ? null
            : TemplateLines(LoadTemplate(arguments).Content);
        var comments = new JsonArray();
        foreach (var comment in review.Comments)
        {
            var item = new JsonObject
            {
                ["page"] = comment.Page,
                ["box"] = new JsonObject
                {
                    ["x"] = comment.X,
                    ["y"] = comment.Y,
                    ["width"] = comment.Width,
                    ["height"] = comment.Height,
                },
                ["lines"] = new JsonArray([.. comment.Lines.Select(line => (JsonNode)JsonValue.Create(line))]),
                ["dataPaths"] = new JsonArray([.. comment.DataPaths.Select(path => (JsonNode)JsonValue.Create(path))]),
                ["text"] = comment.Text,
            };
            if (lines is not null)
            {
                item["source"] = new JsonArray([.. comment.Lines.Select(line => (JsonNode)new JsonObject
                {
                    ["line"] = line,
                    ["text"] = line <= lines.Length ? lines[line - 1] : null,
                })]);
            }

            comments.Add(item);
        }

        return Write(new JsonObject
        {
            ["reviewVersion"] = ReviewDocument.Version,
            ["template"] = review.Template,
            ["sample"] = review.Sample,
            ["record"] = review.Record,
            ["comments"] = comments,
        });
    }

    // The template's lines without their line ends; a final line end doesn't start another line.
    private static string[] TemplateLines(string content)
    {
        var lines = content.ReplaceLineEndings("\n").Split('\n');
        return lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    // The offset of 'offset', or of 'line' and 'column' (1-based), in the text.
    private static int Offset(string text, ToolArguments arguments)
    {
        if (arguments.Int("offset") is { } offset)
        {
            return offset >= 0 && offset <= text.Length
                ? offset
                : throw new ToolArgumentException(string.Create(CultureInfo.InvariantCulture, $"'offset' {offset} is outside the text (0 to {text.Length})."));
        }

        var line = arguments.Int("line") ?? throw new ToolArgumentException("Give 'line' and 'column', or 'offset'.");
        var column = arguments.Int("column") ?? throw new ToolArgumentException("Give 'line' and 'column', or 'offset'.");
        var start = 0;
        for (var current = 1; current < line; current++)
        {
            var next = text.IndexOf('\n', start);
            if (next < 0)
            {
                throw new ToolArgumentException(string.Create(CultureInfo.InvariantCulture, $"'line' {line} is past the end of the text ({current} line(s))."));
            }

            start = next + 1;
        }

        var end = text.IndexOf('\n', start);
        var length = (end < 0 ? text.Length : end) - start;
        if (line < 1 || column < 1 || column > length + 1)
        {
            throw new ToolArgumentException(string.Create(CultureInfo.InvariantCulture, $"'line' {line}, 'column' {column} is outside the text."));
        }

        return start + column - 1;
    }

    // The template: its text and its full name (the path, or template.md in the root for text without a path).
    private (string Content, string Name) LoadTemplate(ToolArguments arguments)
    {
        var text = arguments.String("template");
        var path = arguments.String("templatePath");
        var fullPath = path is null ? null : _root.Resolve(path, "templatePath");
        if (text is not null)
        {
            return (text, fullPath ?? Path.Combine(_root.FullPath, DefaultTemplateName));
        }

        if (fullPath is null)
        {
            throw new ToolArgumentException("Give the template as text ('template') or as a path ('templatePath').");
        }

        return (ReadText(fullPath, path!), fullPath);
    }

    // The data: a JSON array given as JSON or as JSON text (textArgument), or a file (pathArgument).
    private JsonElement? LoadData(ToolArguments arguments, string textArgument, string pathArgument, bool required)
    {
        var value = arguments.Raw(textArgument);
        var path = arguments.String(pathArgument);
        if (value is not null && path is not null)
        {
            throw new ToolArgumentException($"Give '{textArgument}' or '{pathArgument}', not both.");
        }

        string json;
        if (value is { } given)
        {
            if (given.ValueKind != JsonValueKind.String)
            {
                return given.Clone();
            }

            json = given.GetString()!;
        }
        else if (path is not null)
        {
            json = ReadText(_root.Resolve(path, pathArgument), path);
        }
        else if (required)
        {
            throw new ToolArgumentException($"Give the data as JSON ('{textArgument}') or as a path ('{pathArgument}').");
        }
        else
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new ToolArgumentException($"Invalid JSON in '{(value is null ? pathArgument : textArgument)}': {ex.Message}");
        }
    }

    private string ReadText(string fullPath, string path)
    {
        if (!_fileSystem.FileExists(fullPath))
        {
            throw new FileNotFoundException($"The file '{path}' doesn't exist (under the root '{_root.FullPath}').");
        }

        using var reader = new StreamReader(_fileSystem.OpenRead(fullPath));
        return reader.ReadToEnd();
    }

    private string? AssetRoot(ToolArguments arguments)
    {
        if (arguments.String("assets") is not { } assets)
        {
            return null;
        }

        var fullPath = _root.Resolve(assets, "assets");
        return _fileSystem.DirectoryExists(fullPath)
            ? fullPath
            : throw new DirectoryNotFoundException($"The asset root '{assets}' (assets) is not an existing directory.");
    }

    private static PdfAccessibility? ParseAccessibility(ToolArguments arguments) =>
        arguments.String("accessibility") is { } accessibility ? PdfAccessibilityNames.Parse(accessibility) : null;

    private static PdfConformance? ParseConformance(ToolArguments arguments) =>
        arguments.String("conformance") is { } conformance ? PdfConformanceNames.Parse(conformance) : null;

    // The layout report with the record's number or the case it is of, and only the given pages (in pages and events),
    // or without pages (events only).
    private static string FilterLayout(string json, int? record, string? edgeCase, IReadOnlyList<int>? pages, bool eventsOnly)
    {
        var report = JsonNode.Parse(json)!.AsObject();
        report["record"] = record;
        report.Insert(report.IndexOf("record") + 1, "case", edgeCase);
        bool Keep(JsonNode? node, string property) =>
            pages is null || (node?[property] is JsonValue value && value.TryGetValue<int>(out var page) && pages.Contains(page));

        if (eventsOnly)
        {
            report.Remove("pages");
        }
        else if (report["pages"] is JsonArray reportPages)
        {
            report["pages"] = new JsonArray([.. reportPages.Where(page => Keep(page, "number")).Select(page => page!.DeepClone())]);
        }

        if (report["events"] is JsonArray events)
        {
            report["events"] = new JsonArray([.. events.Where(layoutEvent => Keep(layoutEvent, "page")).Select(layoutEvent => layoutEvent!.DeepClone())]);
        }

        return Write(report);
    }

    private static string StateName(SnapshotState state) => state switch
    {
        SnapshotState.Changed => "changed",
        SnapshotState.Added => "added",
        SnapshotState.Removed => "removed",
        _ => "unchanged",
    };

    // Diagnostics in the shape of 'template validate --format json'.
    private static JsonNode DiagnosticsArray(string templateName, IReadOnlyList<TemplateDiagnostic> diagnostics) =>
        JsonNode.Parse(TemplateDiagnosticsJson.Write(Path.GetFileName(templateName), valid: true, diagnostics))!["diagnostics"]!.DeepClone();

    // An error result: the message, and a template's diagnostics in the shape of 'template validate --format json'.
    private static string Error(Exception exception)
    {
        if (exception is not DocumentTemplateException templateError)
        {
            return Write(new JsonObject { ["error"] = ToolWording(exception.Message) });
        }

        var diagnostics = templateError.Diagnostics.Count != 0
            ? templateError.Diagnostics
            : TemplateErrorDiagnostics.FromErrors(
                source: null,
                templateError.Errors.Count != 0 ? templateError.Errors : [templateError.Message],
                TemplateDiagnostic.ErrorCode,
                keepLocation: true);
        // A record's label is its number, or its case name in quotes.
        var record = int.TryParse(templateError.Record, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : (int?)null;
        return Write(new JsonObject
        {
            ["error"] = templateError.Message,
            ["template"] = templateError.TemplateName is { } name ? Path.GetFileName(name) : null,
            ["record"] = record,
            ["case"] = record is null ? templateError.Record?.Trim('\'') : null,
            ["diagnostics"] = DiagnosticsArray(templateError.TemplateName ?? DefaultTemplateName, diagnostics),
        });
    }

    // The service's messages name CLI options; a tool has arguments.
    private static string ToolWording(string message) => message
        .Replace("Use --force to overwrite.", "Pass force: true to overwrite.", StringComparison.Ordinal)
        .Replace("--record ", "record ", StringComparison.Ordinal)
        .Replace("Name pattern (--name)", "A name pattern (name)", StringComparison.Ordinal);

    private static string Write(JsonNode node) => node.ToJsonString(JsonOptions) + "\n";

    private static readonly (string Name, string Schema) Template =
        ("template", """{"type":"string","description":"The template text (Markdown with front matter). Give this or templatePath; with both, this text is used, named after templatePath, with its assets resolved from that file's folder."}""");

    private static readonly (string Name, string Schema) TemplatePath =
        ("templatePath", """{"type":"string","description":"The template file (.md), relative to the root."}""");

    private static readonly (string Name, string Schema) Data =
        ("data", """{"type":["array","string"],"description":"The data: a JSON array of records (or its JSON text). Give this or dataPath."}""");

    private static readonly (string Name, string Schema) DataPath =
        ("dataPath", """{"type":"string","description":"The data file (a JSON array of records), relative to the root."}""");

    private static readonly (string Name, string Schema) Conformance =
        ("conformance", """{"type":"string","enum":["none","pdfa-2b","pdfa-3b"],"description":"PDF/A conformance; overrides the template's 'conformance:'."}""");

    private static readonly (string Name, string Schema) Accessibility =
        ("accessibility", """{"type":"string","enum":["none","pdfua-1"],"description":"Accessibility standard (PDF/UA-1 tags the PDF and adds its rules); overrides the template's 'accessibility:'."}""");

    private static readonly (string Name, string Schema) Assets =
        ("assets", """{"type":"string","description":"The folder images and fonts are read from, relative to the root (default: the template's folder)."}""");

    private static string Schema(params (string Name, string Schema)[] properties) => Schema([], properties);

    // An object schema; 'template' brings 'templatePath' and 'data' brings 'dataPath'.
    private static string Schema(string[] required, params (string Name, string Schema)[] properties)
    {
        var expanded = properties.SelectMany(property => property.Name switch
        {
            "template" => [property, TemplatePath],
            "data" => [property, DataPath],
            _ => new[] { property },
        });
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(expanded.Select(property =>
                KeyValuePair.Create(property.Name, JsonNode.Parse(property.Schema)))),
            ["additionalProperties"] = false,
        };
        if (required.Length != 0)
        {
            schema["required"] = new JsonArray([.. required.Select(name => (JsonNode)JsonValue.Create(name))]);
        }

        return schema.ToJsonString();
    }
}
