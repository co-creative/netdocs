using System.Text.Json;
using Net.Code.Pdf.Templating.Diagnostics;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Rendering.Archiving;

namespace Net.Code.Pdf.Templating.Services;

internal interface ITemplateRenderService
{
    /// <summary>
    /// Renders every record and writes the outputs all or nothing. Cancelling <paramref name="cancellationToken"/>
    /// stops the render with an <see cref="OperationCanceledException"/> and writes nothing. An invalid template,
    /// data payload or record throws a <see cref="DocumentTemplateException"/> naming the template, line and record;
    /// output path problems throw <see cref="ArgumentException"/>, <see cref="InvalidOperationException"/> or
    /// <see cref="IOException"/>.
    /// </summary>
    RenderResult Render(RenderOptions options, CancellationToken cancellationToken = default);

    TemplateValidationReport Validate(TemplateValidationOptions options);

    /// <summary>
    /// Parses a template and returns how its body was read and its warnings. An invalid template throws a
    /// <see cref="DocumentTemplateException"/>.
    /// </summary>
    TemplateExplanation Explain(string templateContent, string templateName);

    /// <summary>
    /// Parses a template and returns the JSON Schema of its data: of the data file (a JSON array of records), or with
    /// <paramref name="record"/> of one record. An invalid template throws a <see cref="DocumentTemplateException"/>.
    /// </summary>
    string Schema(string templateContent, string templateName, bool record);

    /// <summary>
    /// Lays out record <see cref="LayoutOptions.Record"/> (counted from 1) of the data payload without writing a PDF and returns its
    /// layout report. An invalid template, payload or record throws a <see cref="DocumentTemplateException"/>; an
    /// index outside the payload an <see cref="ArgumentOutOfRangeException"/>.
    /// </summary>
    LayoutReport Layout(LayoutOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Parses a template and returns its edge-case records as a JSON array (<see cref="DocumentTemplate.GenerateEdgeCases"/>),
    /// with the first record of <paramref name="sample"/> (a JSON array of records) as the base when given. An invalid
    /// template or sample throws a <see cref="DocumentTemplateException"/>.
    /// </summary>
    string Cases(string templateContent, string templateName, JsonElement? sample, EdgeCaseOptions options);

    /// <summary>
    /// Runs the template's checks on every record of the data payload, laid out without writing a PDF, and returns one
    /// report per record, in order. An invalid template, payload or record throws a <see cref="DocumentTemplateException"/>.
    /// With <see cref="CheckOptions.Cases"/>, the records are the template's edge cases and a case that doesn't bind or
    /// lay out gets a report with its <see cref="CheckReport.Error"/>.
    /// </summary>
    IReadOnlyList<CheckReport> Check(CheckOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renders every record's pages as SVG and compares them with the approved pages in
    /// <see cref="SnapshotOptions.ApprovedDirectory"/> (<see cref="SnapshotFolder"/>): writes the received pages and
    /// the review page, or with <see cref="SnapshotOptions.Approve"/> replaces the approved pages. All or nothing.
    /// </summary>
    SnapshotResult Snapshot(SnapshotOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies the template's fixes (<see cref="TemplateFixer"/>): the safe ones, and with
    /// <paramref name="includeUnsafe"/> the first fix of a diagnostic that has no safe one. Writes nothing.
    /// </summary>
    FixResult Fix(string templateContent, string templateName, bool includeUnsafe);
}

/// <summary>
/// The CLI's batch layer on top of <see cref="DocumentTemplate"/>: a JSON array of records, output files planned
/// from a name pattern, <c>--force</c>, and assets relative to the template file (image paths from record data stay
/// inside the asset root: the template's directory or <c>--assets</c>). Every record is bound and
/// validated before the first file is written.
/// </summary>
internal sealed class TemplateRenderService : ITemplateRenderService
{
    private readonly IDocumentTemplateRenderer? _renderer;
    private readonly ITemplateFileSystem _fileSystem;

    /// <summary>Renders with <see cref="DocumentTemplate"/> and reads and writes the real file system.</summary>
    public TemplateRenderService()
    {
        _fileSystem = new TemplateFileSystem();
    }

    /// <summary>Renders with <see cref="DocumentTemplate"/> and reads and writes through <paramref name="fileSystem"/> (the agent tools' confined file system).</summary>
    public TemplateRenderService(ITemplateFileSystem fileSystem)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
    }

    /// <summary>Writes bound documents with <paramref name="renderer"/> (tests use a stub).</summary>
    public TemplateRenderService(IDocumentTemplateRenderer renderer, ITemplateFileSystem fileSystem)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
    }

    public RenderResult Render(RenderOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        EnsureMarkdownTemplateName(options.TemplateName);
        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName, _fileSystem);
        var records = ResolveRecords(options.Records, options.TemplateName!);
        var template = CreateTemplate(options.TemplateContent, options.TemplateName!, templateBaseDirectory, options.AssetRoot);
        var settings = new RenderSettings
        {
            Conformance = options.Conformance,
            Tagged = options.Tagged,
            Accessibility = options.Accessibility,
            IncludeLayoutReport = options.ReportPath is not null
        };
        if (options.Merge is not null)
        {
            settings = DocumentTemplate.ForMerge(settings);
        }

        var archive = template.ResolveArchiving(settings, recordLabel: null);
        var outputPaths = options.Merge is null
            ? OutputPathPlanner.Plan(records, options.OutputPath, options.NamePattern, _fileSystem)
            : [OutputPathPlanner.PlanMerged(options.OutputPath, _fileSystem)];
        var reportPaths = options.ReportPath is { } reportPath
            ? OutputPathPlanner.PlanReports(outputPaths, reportPath, _fileSystem)
            : null;

        // The reports fall under the same rules as the PDFs: no overwrite without --force, no duplicates.
        EnsureOutputPathsWritable([.. outputPaths, .. reportPaths ?? []], options.Force, _fileSystem);

        // Bind and validate every record before writing anything, so a bad record never leaves a partial batch.
        var images = template.StartRun();
        var bound = new BoundDocument[records.Count];
        for (var i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bound[i] = template.Bind(records[i], new RecordReference(i, null), culture: null, archive.Conformance, archive.Accessibility, images);
        }

        // With --check, every record must pass the template's checks before anything is written.
        if (options.Check)
        {
            var failures = new List<string>();
            for (var i = 0; i < bound.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var record = new RecordReference(i, null);
                var layout = template.LayoutBound(bound[i], settings, archive.Conformance, record, cancellationToken);
                failures.AddRange(template.CheckLaidOut(records[i], record, layout).Failures
                    .Select(result => CheckFailureLine(record, result)));
            }

            if (failures.Count != 0)
            {
                throw new DocumentTemplateException(
                    $"{failures.Count} check(s) failed in '{options.TemplateName}', so nothing was rendered:{Environment.NewLine}" +
                    string.Join(Environment.NewLine, failures),
                    options.TemplateName,
                    line: null,
                    record: null,
                    failures);
            }
        }

        // Write every PDF to a temporary file first and move them into place only when all of them are complete:
        // a failure or cancellation leaves neither partial files nor part of this batch behind, and existing outputs
        // untouched. Once the commit starts it runs to the end.
        using var staging = new StagedOutputFiles(_fileSystem, options.Force);
        if (options.Merge is { } merge)
        {
            var pdf = template.RenderMergedBound(bound.Select((document, i) => (document, new RecordReference(i, null))), merge, cancellationToken);
            using var stream = staging.Create(outputPaths[0]);
            stream.Write(pdf);
        }
        else
        {
            for (var i = 0; i < bound.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteDocument(template, bound[i], settings, archive, new RecordReference(i, null), outputPaths[i], reportPaths?[i], templateBaseDirectory, staging, cancellationToken);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        staging.Commit();

        return new RenderResult([.. outputPaths, .. reportPaths ?? []]) { Warnings = template.WarningsFor(archive.Accessibility) };
    }

    /// <summary>The code of a diagnostic about a record of the data (it names the record in its message).</summary>
    internal const string RecordErrorCode = "DATA";

    public TemplateValidationReport Validate(TemplateValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        try
        {
            EnsureMarkdownTemplateName(options.TemplateName);
        }
        catch (DocumentTemplateException ex)
        {
            return new TemplateValidationReport(false, ex.Errors)
            {
                ErrorDiagnostics = TemplateErrorDiagnostics.FromErrors(null, ex.Errors, TemplateDiagnostic.ErrorCode, keepLocation: true),
            };
        }

        var source = new SourceText(options.TemplateContent);
        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName, _fileSystem);

        var settings = new RenderSettings { Conformance = options.Conformance, Accessibility = options.Accessibility };
        DocumentTemplate template;
        IReadOnlyList<JsonElement> records;
        PdfConformance conformance;
        PdfAccessibility accessibility;
        IReadOnlyList<TemplateWarning> warnings;
        try
        {
            template = CreateTemplate(options.TemplateContent, options.TemplateName!, templateBaseDirectory, options.AssetRoot);
            var archive = template.ResolveArchiving(settings, recordLabel: null);
            conformance = archive.Conformance;
            accessibility = archive.Accessibility;
            warnings = template.WarningsFor(archive.Accessibility);
            if (options.Records is null)
            {
                return new TemplateValidationReport(true, []) { Warnings = warnings, Brand = template.Brand?.Path };
            }

            records = ResolveRecords(options.Records.Value, options.TemplateName!);
        }
        catch (DocumentTemplateException ex)
        {
            return new TemplateValidationReport(false, ex.Errors)
            {
                ErrorDiagnostics = ex.Diagnostics.Count != 0
                    ? ex.Diagnostics
                    : TemplateErrorDiagnostics.FromErrors(source, ex.Errors, TemplateDiagnostic.ErrorCode, keepLocation: false),
            };
        }
        catch (Exception ex)
        {
            return new TemplateValidationReport(false, [ex.Message])
            {
                ErrorDiagnostics = TemplateErrorDiagnostics.FromErrors(null, [ex.Message], TemplateDiagnostic.ErrorCode, keepLocation: true),
            };
        }

        var errors = new List<string>();
        var recordDiagnostics = new List<TemplateDiagnostic>();
        for (var i = 0; i < records.Count; i++)
        {
            try
            {
                // Laid out as well: only measuring the text finds a character a declared font has no glyph for.
                var record = new RecordReference(i, null);
                var bound = template.Bind(records[i], record, culture: null, conformance, accessibility);
                template.LayoutBound(bound, settings, conformance, record, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // One entry per record, with all of that record's errors; a diagnostic per error.
                errors.Add(ex.Message);
                recordDiagnostics.AddRange(TemplateErrorDiagnostics.FromErrors(
                    source,
                    ex is DocumentTemplateException templateError ? templateError.Errors : [ex.Message],
                    RecordErrorCode,
                    keepLocation: true));
            }
        }

        return new TemplateValidationReport(errors.Count == 0, errors)
        {
            Warnings = warnings,
            ErrorDiagnostics = recordDiagnostics,
            Brand = template.Brand?.Path,
        };
    }

    public FixResult Fix(string templateContent, string templateName, bool includeUnsafe)
    {
        ArgumentNullException.ThrowIfNull(templateContent);

        EnsureMarkdownTemplateName(templateName);
        var assets = new FileSystemAssetProvider(_fileSystem, ResolveTemplateBaseDirectory(templateName, _fileSystem), assetRoot: null);
        return TemplateFixer.Apply(templateContent, includeUnsafe, text => TemplateFixer.Diagnose(text, templateName, assets));
    }

    public TemplateExplanation Explain(string templateContent, string templateName)
    {
        ArgumentNullException.ThrowIfNull(templateContent);

        EnsureMarkdownTemplateName(templateName);
        var template = CreateTemplate(templateContent, templateName, ResolveTemplateBaseDirectory(templateName, _fileSystem), assetRoot: null);
        return new TemplateExplanation(template.Outline, template.Warnings)
        {
            Brand = template.Brand,
            Effective = template.EffectiveLook,
        };
    }

    public string Schema(string templateContent, string templateName, bool record)
    {
        ArgumentNullException.ThrowIfNull(templateContent);

        EnsureMarkdownTemplateName(templateName);
        var template = CreateTemplate(templateContent, templateName, ResolveTemplateBaseDirectory(templateName, _fileSystem), assetRoot: null);
        return record ? template.DataSchema : template.DataFileSchema();
    }

    public LayoutReport Layout(LayoutOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        EnsureMarkdownTemplateName(options.TemplateName);
        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName, _fileSystem);
        var template = CreateTemplate(options.TemplateContent, options.TemplateName!, templateBaseDirectory, options.AssetRoot);
        var (records, caseNames) = ResolveRecordsOrCases(template, options.Records, options.Case is not null);
        var index = options.Case is { } name ? CaseIndex(caseNames!, name) : options.Record - 1;
        if (index < 0 || index >= records.Count)
        {
            throw new ArgumentException(
                $"--record {options.Record} is outside the data: it has {records.Count} record(s), counted from 1.");
        }

        var settings = new RenderSettings { Conformance = options.Conformance };
        var archive = template.ResolveArchiving(settings, recordLabel: null);
        var record = new RecordReference(index, caseNames?[index]);
        var bound = template.Bind(records[index], record, culture: null, archive.Conformance, archive.Accessibility);
        return template.LayoutBound(bound, settings, archive.Conformance, record, cancellationToken);
    }

    public string Cases(string templateContent, string templateName, JsonElement? sample, EdgeCaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        EnsureMarkdownTemplateName(templateName);
        var templateBaseDirectory = ResolveTemplateBaseDirectory(templateName, _fileSystem);
        var baseRecord = sample is { } payload ? ResolveRecords(payload, templateName)[0] : (JsonElement?)null;
        var template = CreateTemplate(templateContent, templateName, templateBaseDirectory, assetRoot: null);
        return template.GenerateEdgeCases(baseRecord, options);
    }

    public IReadOnlyList<CheckReport> Check(CheckOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        EnsureMarkdownTemplateName(options.TemplateName);
        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName, _fileSystem);
        var template = CreateTemplate(options.TemplateContent, options.TemplateName!, templateBaseDirectory, options.AssetRoot);
        var (records, caseNames) = ResolveRecordsOrCases(template, options.Records, options.Cases);
        var settings = new RenderSettings { Conformance = options.Conformance };
        var archive = template.ResolveArchiving(settings, recordLabel: null);
        var reports = new List<CheckReport>(records.Count);
        for (var i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = new RecordReference(i, caseNames?[i]);
            var recordSettings = caseNames is null ? settings : settings with { RecordId = caseNames[i] };
            try
            {
                var bound = template.Bind(records[i], record, culture: null, archive.Conformance, archive.Accessibility);
                var layout = template.LayoutBound(bound, recordSettings, archive.Conformance, record, cancellationToken);
                reports.Add(template.CheckLaidOut(records[i], record, layout));
            }
            catch (DocumentTemplateException ex) when (caseNames is not null)
            {
                // specs/edge-case-records: a case that doesn't bind is a finding of that case; the run goes on.
                reports.Add(new CheckReport(template.ReportName, caseNames[i], 0, []) { Error = CaseError(ex) });
            }
        }

        return reports;
    }

    public SnapshotResult Snapshot(SnapshotOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        EnsureMarkdownTemplateName(options.TemplateName);
        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName, _fileSystem);
        var template = CreateTemplate(options.TemplateContent, options.TemplateName!, templateBaseDirectory, options.AssetRoot);
        var (records, caseNames) = ResolveRecordsOrCases(template, options.Records, options.Cases);
        var templateStem = Path.GetFileNameWithoutExtension(options.TemplateName!);
        var names = caseNames is not null && string.IsNullOrWhiteSpace(options.NamePattern)
            ? CaseFileNames(templateStem, caseNames)
            : OutputPathPlanner.PlanNames(records, options.NamePattern, templateStem);
        var settings = new RenderSettings { Conformance = options.Conformance };
        var archive = template.ResolveArchiving(settings, recordLabel: null);

        // Every record is rendered before anything is compared or written.
        var rendered = new List<SnapshotRecord>(records.Count);
        var caseErrors = new List<(int Record, string Case, string Error)>();
        for (var i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = new RecordReference(i, caseNames?[i]);
            var recordSettings = caseNames is null ? settings : settings with { RecordId = caseNames[i] };
            try
            {
                var bound = template.Bind(records[i], record, culture: null, archive.Conformance, archive.Accessibility);
                var (pages, report) = template.RenderSvgBound(bound, recordSettings, archive.Conformance, record, cancellationToken);
                rendered.Add(new SnapshotRecord(names[i], pages, report, i));
            }
            catch (DocumentTemplateException ex) when (caseNames is not null)
            {
                // A case that doesn't bind has no pages; its approved pages, if any, are left alone.
                caseErrors.Add((i, caseNames[i], CaseError(ex)));
            }
        }

        var result = SnapshotFolder.Apply(_fileSystem, options.ApprovedDirectory, rendered, options.Approve, cancellationToken, options.CompareOnly);
        return result with { CaseErrors = caseErrors };
    }

    /// <summary>
    /// The page names of edge cases: <c>&lt;template&gt;.&lt;case&gt;</c> with the case name lower-cased, <c>[]</c>
    /// dropped and every run of other characters than letters, digits and dots made one <c>-</c>
    /// (<c>invoice.negative-items.amount</c>); a name that is already taken gets <c>-2</c>, <c>-3</c>, ...
    /// </summary>
    internal static IReadOnlyList<string> CaseFileNames(string templateStem, IReadOnlyList<string> caseNames)
    {
        var stem = FileNameSanitizer.Sanitize(templateStem);
        stem = string.IsNullOrWhiteSpace(stem) ? "document" : stem;
        var names = new List<string>(caseNames.Count);
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var caseName in caseNames)
        {
            var slug = new System.Text.StringBuilder();
            foreach (var c in caseName.Replace("[]", string.Empty, StringComparison.Ordinal).ToLowerInvariant())
            {
                if (char.IsAsciiLetterOrDigit(c) || c == '.')
                {
                    slug.Append(c);
                }
                else if (slug.Length != 0 && slug[^1] != '-')
                {
                    slug.Append('-');
                }
            }

            var name = $"{stem}.{slug.ToString().Trim('-')}";
            var candidate = name;
            for (var n = 2; !unique.Add(candidate); n++)
            {
                candidate = $"{name}-{n}";
            }

            names.Add(candidate);
        }

        return names;
    }

    // The payload's records, or the template's edge cases (with the payload's first record as the base) and their names.
    private static (IReadOnlyList<JsonElement> Records, IReadOnlyList<string>? CaseNames) ResolveRecordsOrCases(
        DocumentTemplate template,
        JsonElement? payload,
        bool cases)
    {
        if (!cases)
        {
            return payload is { } records
                ? (ResolveRecords(records, template.Name), null)
                : throw DataError("Data payload is required", template.Name, record: null);
        }

        var sample = payload is { } data ? ResolveRecords(data, template.Name)[0] : (JsonElement?)null;
        using var document = JsonDocument.Parse(template.GenerateEdgeCases(sample));
        var generated = document.RootElement.EnumerateArray().Select(record => record.Clone()).ToList();
        if (generated.Count == 0)
        {
            throw DataError("The template's data shape has no fields to vary, so there are no edge cases", template.Name, record: null);
        }

        var names = generated.Select(record => record.GetProperty(EdgeCaseGenerator.CaseField).GetString()!).ToList();
        return (generated, names);
    }

    /// <summary>The position of the edge case <paramref name="name"/>; an unknown name names the closest one.</summary>
    internal static int CaseIndex(IReadOnlyList<string> caseNames, string name)
    {
        var index = caseNames.ToList().IndexOf(name);
        if (index >= 0)
        {
            return index;
        }

        var suggestion = NameSuggestion.Find(name, caseNames);
        throw new ArgumentException($"The template has no edge case '{name}'." + (suggestion is null
            ? $" It has {caseNames.Count}, such as '{caseNames[0]}'."
            : $" Did you mean '{suggestion}'?"));
    }

    // A case's problem as one text: every located error, else the message.
    private static string CaseError(DocumentTemplateException exception) =>
        exception.Errors.Count != 0 ? string.Join("\n", exception.Errors) : exception.Message;

    /// <summary>A failed check as one line: <c>record 17, check "fits one page": 2 pages, max 1 (page 2, line 34)</c>.</summary>
    internal static string CheckFailureLine(RecordReference record, CheckResult result) =>
        $"record {record}, check \"{result.Name}\": {result.Message}";

    /// <summary>A failed check of an edge case: <c>case "unbroken customer.name", check "no overflow": OVERFLOW ...</c>.</summary>
    internal static string CaseFailureLine(string caseName, CheckResult result) =>
        $"case \"{caseName}\", check \"{result.Name}\": {result.Message}";

    /// <summary>An edge case that doesn't bind: <c>case "non-ASCII customer.name": invalid: ...</c>, one problem per line.</summary>
    internal static string CaseErrorLine(string caseName, string error) =>
        $"case \"{caseName}\": invalid: {error.Replace("\n", Environment.NewLine + "  ", StringComparison.Ordinal)}";

    private DocumentTemplate CreateTemplate(
        string content,
        string templateName,
        string? templateBaseDirectory,
        string? assetRoot)
    {
        return DocumentTemplate.Create(
            content,
            templateName,
            new FileSystemAssetProvider(_fileSystem, templateBaseDirectory, assetRoot));
    }

    private void WriteDocument(
        DocumentTemplate template,
        BoundDocument bound,
        RenderSettings settings,
        PdfArchiveOptions archive,
        RecordReference record,
        string outputPath,
        string? reportPath,
        string? templateBaseDirectory,
        StagedOutputFiles staging,
        CancellationToken cancellationToken)
    {
        // Render before creating the file, so a layout error never creates one.
        var document = _renderer is null
            ? template.RenderBoundDocument(bound, settings, archive, record, cancellationToken)
            : null;

        using (var stream = staging.Create(outputPath))
        {
            if (document is not null)
            {
                stream.Write(document.Pdf);
            }
            else
            {
                _renderer!.Render(bound.Spec, stream, templateBaseDirectory);
            }
        }

        if (reportPath is not null)
        {
            var report = document?.LayoutReport
                ?? template.LayoutBound(bound, settings, archive.Conformance, record, cancellationToken);
            using var reportStream = staging.Create(reportPath);
            reportStream.Write(report.ToJsonUtf8());
        }
    }

    /// <summary>
    /// The records of the data payload: a non-empty JSON array of objects. Anything else is a
    /// <see cref="DocumentTemplateException"/> naming the template (and the record).
    /// </summary>
    private static IReadOnlyList<JsonElement> ResolveRecords(JsonElement records, string templateName)
    {
        if (records.ValueKind != JsonValueKind.Array)
        {
            throw DataError($"Data payload root must be a JSON array, not {records.ValueKind}", templateName, record: null);
        }

        var resolved = new List<JsonElement>();

        var index = 0;
        foreach (var record in records.EnumerateArray())
        {
            if (record.ValueKind != JsonValueKind.Object)
            {
                var label = new RecordReference(index, null).ToString();
                throw DataError(
                    $"Each record in the data payload array must be a JSON object; record {label} is {record.ValueKind}",
                    templateName,
                    label);
            }

            resolved.Add(record.Clone());
            index++;
        }

        if (resolved.Count == 0)
        {
            throw DataError("Data payload array must contain at least one record", templateName, record: null);
        }

        return resolved;
    }

    private static DocumentTemplateException DataError(string message, string templateName, string? record)
    {
        var location = record is null ? $"in '{templateName}'" : $"in '{templateName}' for record {record}";
        return new DocumentTemplateException($"{message} ({location}).", templateName, line: null, record);
    }

    private static void EnsureOutputPathsWritable(
        IReadOnlyList<string> outputPaths,
        bool force,
        ITemplateFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);

        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var outputPath in outputPaths)
        {
            var fullPath = fileSystem.GetFullPath(outputPath);

            if (!unique.Add(fullPath))
            {
                throw new InvalidOperationException($"Duplicate output path is not allowed: '{fullPath}'.");
            }

            if (!force && fileSystem.FileExists(fullPath))
            {
                throw new IOException($"Output file already exists: '{fullPath}'. Use --force to overwrite.");
            }
        }
    }

    private static string? ResolveTemplateBaseDirectory(string? templateName, ITemplateFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);

        if (string.IsNullOrWhiteSpace(templateName))
        {
            return null;
        }

        var fullPath = fileSystem.GetFullPath(templateName);
        return fileSystem.GetDirectoryName(fullPath);
    }

    private static void EnsureMarkdownTemplateName(string? templateName)
    {
        if (string.IsNullOrWhiteSpace(templateName))
        {
            throw new DocumentTemplateException(
                "Template name with .md or .markdown extension is required.",
                templateName,
                line: null,
                record: null);
        }

        var extension = Path.GetExtension(templateName);
        if (extension.Equals(".md", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new DocumentTemplateException(
            $"Unsupported template format '{extension}'. Only Markdown templates (.md, .markdown) are supported " +
            $"(in '{templateName}').",
            templateName,
            line: null,
            record: null);
    }
}
