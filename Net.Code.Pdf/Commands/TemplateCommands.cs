using System.Globalization;
using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Checks;
using Net.Code.Pdf.Templating.Diagnostics;
using Net.Code.Pdf.Templating.Services;
using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.Commands;

/// <summary>
/// The <c>template render</c>, <c>template validate</c>, <c>template explain</c>, <c>template schema</c>,
/// <c>template cases</c>, <c>template layout</c>, <c>template check</c>, <c>template snapshot</c> and <c>template fix</c> commands. <see cref="NetPdfCommandLine"/> maps the
/// command line onto these methods; they read STDIN from and write their messages to the given reader and writers
/// (the console by default).
/// </summary>
internal sealed class TemplateCommands
{
    private readonly ITemplateRenderService _templateService = new TemplateRenderService();
    private readonly TextReader? _input;
    private readonly TextWriter? _output;
    private readonly TextWriter? _error;

    /// <summary>Reads <see cref="Console.In"/> and writes to <see cref="Console.Out"/> and <see cref="Console.Error"/>.</summary>
    public TemplateCommands()
        : this(input: null, output: null, error: null)
    {
    }

    /// <summary>Uses the given reader and writers; a null one means the console.</summary>
    public TemplateCommands(TextReader? input, TextWriter? output, TextWriter? error)
    {
        _input = input;
        _output = output;
        _error = error;
    }

    // Resolved on every use, so a redirected console is honoured.
    private TextReader Input => _input ?? Console.In;

    private TextWriter Output => _output ?? Console.Out;

    private TextWriter Error => _error ?? Console.Error;

    public int Render(
        string template,
        string? data,
        string output,
        string? name = null,
        bool force = false,
        string? conformance = null,
        string? assets = null,
        CancellationToken cancellationToken = default,
        string? report = null,
        bool check = false,
        bool? tagged = null,
        string? accessibility = null,
        bool merged = false,
        bool doubleSided = false)
    {
        try
        {
            var level = ParseConformance(conformance);
            var standard = ParseAccessibility(accessibility);
            CheckMergedOptions(merged, doubleSided, name, report, level, standard, tagged);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var assetRoot = NormalizeAssetRoot(assets);
            var templateContent = File.ReadAllText(templatePath);
            var records = LoadJsonPayload(data);
            if (report is not null && string.IsNullOrWhiteSpace(report))
            {
                throw new ArgumentException("The report path (--report) is empty.", nameof(report));
            }

            var result = _templateService.Render(
                new RenderOptions(
                    TemplateContent: templateContent,
                    TemplateName: templatePath,
                    Records: records,
                    OutputPath: output,
                    NamePattern: name,
                    Force: force,
                    Conformance: level,
                    AssetRoot: assetRoot,
                    ReportPath: report,
                    Check: check,
                    Tagged: tagged,
                    Accessibility: standard,
                    Merge: merged ? new MergeSettings { DoubleSided = doubleSided } : null),
                cancellationToken);

            // Warnings are about the template, so they are written once, whatever the number of records.
            foreach (var warning in result.Warnings)
            {
                Error.WriteLine($"Warning: {Path.GetFileName(templatePath)} {warning}");
            }

            Output.WriteLine($"Created {result.WrittenFiles.Count} file(s):");
            foreach (var path in result.WrittenFiles)
            {
                Output.WriteLine(path);
            }

            return 0;
        }
        catch (OperationCanceledException)
        {
            Error.WriteLine("Cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    // One PDF for the printer: options about separate files, archives or accessibility would be ignored, so they are refused.
    private static void CheckMergedOptions(
        bool merged,
        bool doubleSided,
        string? name,
        string? report,
        PdfConformance? conformance,
        PdfAccessibility? accessibility,
        bool? tagged)
    {
        if (!merged)
        {
            if (doubleSided)
            {
                throw new ArgumentException("--double-sided is only for --merged: separate PDFs each start on their own sheet.");
            }

            return;
        }

        if (name is not null)
        {
            throw new ArgumentException("--name can't be combined with --merged: there is one PDF, named by --output.");
        }

        var refused = report is not null ? "--report"
            : conformance is not (null or PdfConformance.None) ? "--conformance"
            : accessibility is not (null or PdfAccessibility.None) ? "--accessibility"
            : tagged == true ? "--tagged"
            : null;
        if (refused is not null)
        {
            throw new ArgumentException($"{refused} can't be combined with --merged: a merged PDF is for printing. Render separate PDFs for it.");
        }
    }

    public int Validate(
        string template,
        string? data = null,
        string? conformance = null,
        string? assets = null,
        bool warningsAsErrors = false,
        string? format = null,
        string? accessibility = null)
    {
        try
        {
            var json = ParseFormat(format);
            var level = ParseConformance(conformance);
            var standard = ParseAccessibility(accessibility);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var assetRoot = NormalizeAssetRoot(assets);
            var templateContent = File.ReadAllText(templatePath);
            JsonElement? payload = string.IsNullOrWhiteSpace(data) ? null : LoadJsonPayload(data);

            var result = _templateService.Validate(
                new TemplateValidationOptions(
                    TemplateContent: templateContent,
                    TemplateName: templatePath,
                    Records: payload,
                    Conformance: level,
                    AssetRoot: assetRoot,
                    Accessibility: standard));

            var success = result.IsValid && (result.Warnings.Count == 0 || !warningsAsErrors);
            if (json)
            {
                Output.Write(TemplateDiagnosticsJson.Write(Path.GetFileName(templatePath), result.IsValid, result.Diagnostics));
                return success ? 0 : 1;
            }

            if (success)
            {
                Output.WriteLine("Template is valid.");
                if (result.Brand is not null)
                {
                    Output.WriteLine($"Brand: {result.Brand}");
                }

                WriteWarnings(Output, result.Warnings);
                return 0;
            }

            if (result.IsValid)
            {
                Error.WriteLine(
                    $"Template validation failed: {result.Warnings.Count} warning(s), which --warnings-as-errors makes errors.");
            }
            else
            {
                Error.WriteLine("Template validation failed:");
                foreach (var error in result.Errors)
                {
                    Error.WriteLine($"- {error}");
                }
            }

            WriteWarnings(Error, result.Warnings);
            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Applies the template's fixes and writes the template in place (<c>template fix</c>): the safe fixes, and with
    /// <paramref name="includeUnsafe"/> the first fix of each diagnostic that has only unsafe ones, in rounds until
    /// none applies (at most 10). Prints every change with its line; with <paramref name="dryRun"/> prints a unified
    /// diff and writes nothing. Exit code 0 when the result has no errors.
    /// </summary>
    public int Fix(string template, bool includeUnsafe = false, bool dryRun = false)
    {
        try
        {
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var bytes = File.ReadAllBytes(templatePath);
            var bom = bytes.AsSpan().StartsWith(Utf8Bom);
            var before = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bom ? bytes[Utf8Bom.Length..] : bytes);

            var result = _templateService.Fix(before, templatePath, includeUnsafe);
            var name = Path.GetFileName(templatePath);
            foreach (var applied in result.Applied)
            {
                var line = applied.Fix.Edits.Count == 0 ? applied.Diagnostic.Line : applied.Fix.Edits[0].Line;
                Output.WriteLine($"line {line}: {applied.Diagnostic.Code} {applied.Fix.Title}");
            }

            if (!result.Changed)
            {
                Output.WriteLine($"Nothing to fix in {name}.");
            }
            else if (dryRun)
            {
                Output.Write(UnifiedDiff.Create(before, result.Text, $"a/{name}", $"b/{name}"));
                Output.WriteLine($"Dry run: {result.Applied.Count} fix(es) not written.");
            }
            else
            {
                File.WriteAllBytes(templatePath, [.. (bom ? Utf8Bom : []), .. Encoding.UTF8.GetBytes(result.Text)]);
                Output.WriteLine($"Fixed {result.Applied.Count} issue(s) in {name}.");
            }

            var errors = result.Diagnostics.Where(diagnostic => diagnostic.Severity == TemplateDiagnosticSeverity.Error).ToList();
            var warnings = result.Diagnostics.Where(diagnostic => diagnostic.Severity == TemplateDiagnosticSeverity.Warning).ToList();
            if (warnings.Count != 0)
            {
                Output.WriteLine($"Warnings ({warnings.Count}):");
                foreach (var warning in warnings)
                {
                    Output.WriteLine($"- line {warning.Line}: {warning.Code} {warning.Message}");
                }
            }

            if (errors.Count == 0)
            {
                return 0;
            }

            Error.WriteLine($"{name} still has errors:");
            foreach (var error in errors)
            {
                Error.WriteLine($"- line {error.Line}: {error.Message}");
            }

            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    private static bool ParseFormat(string? format) => (format ?? "text") switch
    {
        "text" => false,
        "json" => true,
        _ => throw new ArgumentException($"Unknown format '{format}'; use text or json.", nameof(format))
    };

    /// <summary>
    /// Prints how the template's body was read, one line per block (template line, kind indented by nesting, detail
    /// and the codes of its warnings), then the warnings. With <paramref name="effective"/>, first the brand and every
    /// look key in effect with its value and source (<c>theme.fontSize = 11 (template)</c>).
    /// </summary>
    public int Explain(string template, bool effective = false)
    {
        try
        {
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var explanation = _templateService.Explain(File.ReadAllText(templatePath), templatePath);

            if (effective)
            {
                Output.WriteLine($"Brand: {explanation.Brand?.Path ?? "none"}");
                foreach (var value in explanation.Effective)
                {
                    Output.WriteLine($"{value.Key} = {value.Value} ({EffectiveLook.Describe(value, explanation.Brand)})");
                }

                Output.WriteLine();
            }

            var lineWidth = explanation.Outline.Count == 0 ? 1 : explanation.Outline.Max(entry => entry.Line).ToString(CultureInfo.InvariantCulture).Length;
            var kindWidth = explanation.Outline.Count == 0 ? 0 : explanation.Outline.Max(entry => (2 * entry.Depth) + entry.Kind.Length);
            foreach (var entry in explanation.Outline)
            {
                var line = new StringBuilder();
                line.Append(entry.Line.ToString(CultureInfo.InvariantCulture).PadLeft(lineWidth))
                    .Append("  ")
                    .Append((new string(' ', 2 * entry.Depth) + entry.Kind).PadRight(kindWidth));
                if (entry.Detail.Length != 0)
                {
                    line.Append("  ").Append(entry.Detail);
                }

                if (entry.WarningCodes.Count != 0)
                {
                    line.Append("  warning ").Append(string.Join(", ", entry.WarningCodes));
                }

                Output.WriteLine(line.ToString().TrimEnd());
            }

            Output.WriteLine();
            if (explanation.Warnings.Count == 0)
            {
                Output.WriteLine("No warnings.");
            }
            else
            {
                WriteWarnings(Output, explanation.Warnings);
            }

            return 0;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Writes the JSON Schema of the template's data file (a JSON array of records), or with <paramref name="record"/>
    /// of one record, to <paramref name="output"/> or, without it, to the output writer. An existing output file is
    /// only overwritten with <paramref name="force"/>.
    /// </summary>
    public int Schema(string template, string? output = null, bool force = false, bool record = false)
    {
        try
        {
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var schema = _templateService.Schema(File.ReadAllText(templatePath), templatePath, record);
            if (output is null)
            {
                Output.Write(schema);
                return 0;
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                throw new ArgumentException("The output path (--output) is empty.", nameof(output));
            }

            var outputPath = Path.GetFullPath(output);
            if (File.Exists(outputPath) && !force)
            {
                throw new IOException($"Output file already exists: '{outputPath}'. Use --force to overwrite.");
            }

            File.WriteAllText(outputPath, schema, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Output.WriteLine($"Created {outputPath}");
            return 0;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Writes the template's edge-case records (a JSON array) to <paramref name="output"/>, with the first record of
    /// <paramref name="sample"/> as the base when given, and prints how many there are. An existing output file is only
    /// overwritten with <paramref name="force"/>.
    /// </summary>
    public int Cases(string template, string output, string? sample = null, int many = EdgeCaseOptions.DefaultManyItems, bool force = false)
    {
        try
        {
            var templatePath = NormalizeExistingPath(template, nameof(template));
            if (string.IsNullOrWhiteSpace(output))
            {
                throw new ArgumentException("The output path (--output) is empty.", nameof(output));
            }

            if (many < 2)
            {
                throw new ArgumentException($"--many must be at least 2, not {many}.", nameof(many));
            }

            var outputPath = Path.GetFullPath(output);
            if (File.Exists(outputPath) && !force)
            {
                throw new IOException($"Output file already exists: '{outputPath}'. Use --force to overwrite.");
            }

            var cases = _templateService.Cases(
                File.ReadAllText(templatePath),
                templatePath,
                sample is null ? null : LoadJsonPayload(sample),
                new EdgeCaseOptions { ManyItems = many });
            File.WriteAllText(outputPath, cases, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            using var document = JsonDocument.Parse(cases);
            Output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"Created {outputPath} with {document.RootElement.GetArrayLength()} case(s)."));
            return 0;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Lays out record <paramref name="record"/> (counted from 1, the first by default) of the data without writing a PDF and
    /// prints its layout report (JSON) to the output writer. Writes no file.
    /// </summary>
    public int Layout(
        string template,
        string? data,
        int record = 1,
        string? conformance = null,
        string? assets = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var level = ParseConformance(conformance);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var assetRoot = NormalizeAssetRoot(assets);
            var report = _templateService.Layout(
                new LayoutOptions(
                    TemplateContent: File.ReadAllText(templatePath),
                    TemplateName: templatePath,
                    Records: LoadJsonPayload(data),
                    Record: record,
                    Conformance: level,
                    AssetRoot: assetRoot),
                cancellationToken);
            Output.Write(report.ToJson());
            return 0;
        }
        catch (OperationCanceledException)
        {
            Error.WriteLine("Cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Runs the template's checks on every record of the data, laid out without writing a PDF, and prints one line per
    /// failed check and a summary (<paramref name="format"/> <c>text</c>), or the results as JSON (<c>json</c>), to the
    /// output writer. Returns 1 when a check fails. Writes no file. With <paramref name="cases"/>, checks the template's
    /// edge cases instead (with the first record of <paramref name="data"/>, when given, as the base): lines name the
    /// case, and a case that doesn't bind is a failure of that case.
    /// </summary>
    public int Check(
        string template,
        string? data,
        string? format = null,
        string? conformance = null,
        string? assets = null,
        CancellationToken cancellationToken = default,
        bool cases = false)
    {
        try
        {
            var json = (format ?? "text") switch
            {
                "text" => false,
                "json" => true,
                _ => throw new ArgumentException($"Unknown format '{format}'; use text or json.", nameof(format))
            };
            var level = ParseConformance(conformance);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var assetRoot = NormalizeAssetRoot(assets);
            var reports = _templateService.Check(
                new CheckOptions(
                    TemplateContent: File.ReadAllText(templatePath),
                    TemplateName: templatePath,
                    Records: LoadOptionalPayload(data, cases),
                    Conformance: level,
                    AssetRoot: assetRoot,
                    Cases: cases),
                cancellationToken);
            var summary = CheckSummary.Of(reports);
            if (json)
            {
                Output.Write(CheckReportJson.WriteBatch(Path.GetFileName(templatePath), reports));
                return summary.Success ? 0 : 1;
            }

            if (summary.Checks == 0 && summary.Errors == 0)
            {
                Output.WriteLine($"{Path.GetFileName(templatePath)} has no checks (no 'checks:' in its front matter).");
                return 0;
            }

            for (var i = 0; i < reports.Count; i++)
            {
                var report = reports[i];
                if (cases && report.Error is { } error)
                {
                    Output.WriteLine(TemplateRenderService.CaseErrorLine(report.Record!, error));
                    continue;
                }

                foreach (var failure in report.Failures)
                {
                    Output.WriteLine(cases
                        ? TemplateRenderService.CaseFailureLine(report.Record!, failure)
                        : TemplateRenderService.CheckFailureLine(new RecordReference(i, null), failure));
                }
            }

            var what = cases ? "case(s)" : "record(s)";
            var errors = summary.Errors == 0 ? string.Empty : $", {summary.Errors} case(s) invalid";
            Output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{reports.Count} {what}: {summary.Passed} check(s) passed, {summary.Failed} failed, {summary.Skipped} skipped{errors}."));
            return summary.Success ? 0 : 1;
        }
        catch (OperationCanceledException)
        {
            Error.WriteLine("Cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Renders every record's pages as SVG and compares them with the approved pages in <paramref name="approved"/>:
    /// prints one line per page that is not unchanged and a summary, writes the received pages and review.html, and
    /// returns 1 when anything changed. With <paramref name="approve"/> the received pages become the approved ones
    /// and the command returns 0. With <paramref name="cases"/>, snapshots the template's edge cases instead (with the
    /// first record of <paramref name="data"/>, when given, as the base), each named after its case; a case that
    /// doesn't bind is printed and makes the command return 1, approved or not.
    /// </summary>
    public int Snapshot(
        string template,
        string? data,
        string approved,
        string? name = null,
        bool approve = false,
        string? conformance = null,
        string? assets = null,
        CancellationToken cancellationToken = default,
        bool cases = false)
    {
        try
        {
            var level = ParseConformance(conformance);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var assetRoot = NormalizeAssetRoot(assets);
            if (string.IsNullOrWhiteSpace(approved))
            {
                throw new ArgumentException("The approved folder (--approved) is empty.", nameof(approved));
            }

            var result = _templateService.Snapshot(
                new SnapshotOptions(
                    TemplateContent: File.ReadAllText(templatePath),
                    TemplateName: templatePath,
                    Records: LoadOptionalPayload(data, cases),
                    ApprovedDirectory: approved,
                    NamePattern: name,
                    Approve: approve,
                    Conformance: level,
                    AssetRoot: assetRoot,
                    Cases: cases),
                cancellationToken);

            foreach (var (_, caseName, error) in result.CaseErrors)
            {
                Output.WriteLine(TemplateRenderService.CaseErrorLine(caseName, error));
            }

            foreach (var page in result.Pages.Where(page => page.State != SnapshotState.Unchanged))
            {
                Output.WriteLine($"{StateName(page.State),-9} {page.FileName}");
            }

            int Count(SnapshotState state) => result.Pages.Count(page => page.State == state);
            Output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{result.Pages.Count} page(s): {Count(SnapshotState.Unchanged)} unchanged, {Count(SnapshotState.Changed)} changed, {Count(SnapshotState.Added)} added, {Count(SnapshotState.Removed)} removed."));
            if (result.CaseErrors.Count != 0)
            {
                Output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{result.CaseErrors.Count} case(s) invalid."));
            }

            if (result.Approved)
            {
                Output.WriteLine(result.HasChanges ? $"Approved in {result.ApprovedDirectory}." : "Nothing to approve.");
                return result.CaseErrors.Count == 0 ? 0 : 1;
            }

            if (result.ReviewPath is not null)
            {
                Output.WriteLine($"Review: {result.ReviewPath}");
            }

            return result.HasChanges || result.CaseErrors.Count != 0 ? 1 : 0;
        }
        catch (OperationCanceledException)
        {
            Error.WriteLine("Cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string StateName(SnapshotState state) => state switch
    {
        SnapshotState.Changed => "changed",
        SnapshotState.Added => "added",
        SnapshotState.Removed => "removed",
        _ => "unchanged",
    };

    private static void WriteWarnings(TextWriter writer, IReadOnlyList<TemplateWarning> warnings)
    {
        if (warnings.Count == 0)
        {
            return;
        }

        writer.WriteLine($"Warnings ({warnings.Count}):");
        foreach (var warning in warnings)
        {
            writer.WriteLine($"- {warning}");
        }
    }

    private static PdfAccessibility? ParseAccessibility(string? accessibility)
    {
        return accessibility is null ? null : PdfAccessibilityNames.Parse(accessibility);
    }

    private static PdfConformance? ParseConformance(string? conformance)
    {
        return conformance is null ? null : PdfConformanceNames.Parse(conformance);
    }

    /// <summary>The full path of <c>--assets</c>, which must be an existing directory; null without the option.</summary>
    private static string? NormalizeAssetRoot(string? assets)
    {
        if (assets is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(assets))
        {
            throw new ArgumentException("The asset root (--assets) is empty.", nameof(assets));
        }

        var fullPath = Path.GetFullPath(assets);
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"The asset root '{fullPath}' (--assets) is not an existing directory.");
        }

        return fullPath;
    }

    private static string NormalizeExistingPath(string path, string argumentName)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path is required.", argumentName);
        }

        var fullPath = Path.GetFullPath(path);
        PathValidator.EnsureInputFilesExist([fullPath]);

        return fullPath;
    }

    // Without --data: with --cases no sample, otherwise one empty record.
    private JsonElement? LoadOptionalPayload(string? data, bool cases) =>
        data is null && cases ? null : LoadJsonPayload(data);

    // The records of --data; without it one empty record (a book has no data), as with [{}].
    private JsonElement LoadJsonPayload(string? data)
    {
        if (data is null)
        {
            using var empty = JsonDocument.Parse("[{}]");
            return empty.RootElement.Clone();
        }

        if (string.IsNullOrWhiteSpace(data))
        {
            throw new ArgumentException("Data source is required.", nameof(data));
        }

        string json;

        if (data == "-")
        {
            json = Input.ReadToEnd();
        }
        else
        {
            var dataPath = NormalizeExistingPath(data, nameof(data));
            json = File.ReadAllText(dataPath);
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Invalid JSON payload: {ex.Message}", ex);
        }
    }
}
