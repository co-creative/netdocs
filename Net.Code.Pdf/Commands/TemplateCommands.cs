using System.Globalization;
using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Checks;
using Net.Code.Pdf.Templating.Services;
using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.Commands;

/// <summary>
/// The <c>template render</c>, <c>template validate</c>, <c>template explain</c>, <c>template schema</c>,
/// <c>template layout</c>, <c>template check</c> and <c>template snapshot</c> commands. <see cref="NetPdfCommandLine"/> maps the
/// command line onto these methods; they read STDIN from and write their messages to the given reader and writers
/// (the console by default).
/// </summary>
public sealed class TemplateCommands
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
        string data,
        string output,
        string? name = null,
        bool force = false,
        string? conformance = null,
        string? assets = null,
        CancellationToken cancellationToken = default,
        string? report = null,
        bool check = false)
    {
        try
        {
            var level = ParseConformance(conformance);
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
                    Check: check),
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

    public int Validate(
        string template,
        string? data = null,
        string? conformance = null,
        string? assets = null,
        bool warningsAsErrors = false)
    {
        try
        {
            var level = ParseConformance(conformance);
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
                    AssetRoot: assetRoot));

            if (result.IsValid && (result.Warnings.Count == 0 || !warningsAsErrors))
            {
                Output.WriteLine("Template is valid.");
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
    /// Prints how the template's body was read, one line per block (template line, kind indented by nesting, detail
    /// and the codes of its warnings), then the warnings.
    /// </summary>
    public int Explain(string template)
    {
        try
        {
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var explanation = _templateService.Explain(File.ReadAllText(templatePath), templatePath);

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
    /// Lays out record <paramref name="index"/> (0-based, the first by default) of the data without writing a PDF and
    /// prints its layout report (JSON) to the output writer. Writes no file.
    /// </summary>
    public int Layout(
        string template,
        string data,
        int index = 0,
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
                    Index: index,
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
    /// output writer. Returns 1 when a check fails. Writes no file.
    /// </summary>
    public int Check(
        string template,
        string data,
        string? format = null,
        string? conformance = null,
        string? assets = null,
        CancellationToken cancellationToken = default)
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
                    Records: LoadJsonPayload(data),
                    Conformance: level,
                    AssetRoot: assetRoot),
                cancellationToken);
            var summary = CheckSummary.Of(reports);
            if (json)
            {
                Output.Write(CheckReportJson.WriteBatch(Path.GetFileName(templatePath), reports));
                return summary.Failed == 0 ? 0 : 1;
            }

            if (summary.Checks == 0)
            {
                Output.WriteLine($"{Path.GetFileName(templatePath)} has no checks (no 'checks:' in its front matter).");
                return 0;
            }

            for (var i = 0; i < reports.Count; i++)
            {
                foreach (var failure in reports[i].Failures)
                {
                    Output.WriteLine(TemplateRenderService.CheckFailureLine(new RecordReference(i, null), failure));
                }
            }

            Output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{reports.Count} record(s): {summary.Passed} check(s) passed, {summary.Failed} failed, {summary.Skipped} skipped."));
            return summary.Failed == 0 ? 0 : 1;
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
    /// and the command returns 0.
    /// </summary>
    public int Snapshot(
        string template,
        string data,
        string approved,
        string? name = null,
        bool approve = false,
        string? conformance = null,
        string? assets = null,
        CancellationToken cancellationToken = default)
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
                    Records: LoadJsonPayload(data),
                    ApprovedDirectory: approved,
                    NamePattern: name,
                    Approve: approve,
                    Conformance: level,
                    AssetRoot: assetRoot),
                cancellationToken);

            foreach (var page in result.Pages.Where(page => page.State != SnapshotState.Unchanged))
            {
                Output.WriteLine($"{StateName(page.State),-9} {page.FileName}");
            }

            int Count(SnapshotState state) => result.Pages.Count(page => page.State == state);
            Output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{result.Pages.Count} page(s): {Count(SnapshotState.Unchanged)} unchanged, {Count(SnapshotState.Changed)} changed, {Count(SnapshotState.Added)} added, {Count(SnapshotState.Removed)} removed."));
            if (result.Approved)
            {
                Output.WriteLine(result.HasChanges ? $"Approved in {result.ApprovedDirectory}." : "Nothing to approve.");
                return 0;
            }

            if (result.ReviewPath is not null)
            {
                Output.WriteLine($"Review: {result.ReviewPath}");
            }

            return result.HasChanges ? 1 : 0;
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

    private JsonElement LoadJsonPayload(string data)
    {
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
