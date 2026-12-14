using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Rendering.Archiving;

namespace Net.Code.Pdf.Templating.Services;

public interface ITemplateRenderService
{
    /// <summary>
    /// Renders every record and writes the outputs all or nothing. Cancelling <paramref name="cancellationToken"/>
    /// stops the render with an <see cref="OperationCanceledException"/> and writes nothing.
    /// </summary>
    RenderResult Render(RenderOptions options, CancellationToken cancellationToken = default);

    ValidationResult Validate(TemplateValidationOptions options);
}

/// <summary>
/// The CLI's batch layer on top of <see cref="DocumentTemplate"/>: a JSON array of records, output files planned
/// from a name pattern, <c>--force</c>, and assets relative to the template file. Every record is bound and
/// validated before the first file is written.
/// </summary>
public sealed class TemplateRenderService : ITemplateRenderService
{
    private readonly IDocumentTemplateRenderer? _renderer;
    private readonly ITemplateFileSystem _fileSystem;

    /// <summary>Renders with <see cref="DocumentTemplate"/> and reads and writes the real file system.</summary>
    public TemplateRenderService()
    {
        _fileSystem = new TemplateFileSystem();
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
        var records = ResolveRecords(options.Records);
        var template = Run(() => CreateTemplate(options.TemplateContent, options.TemplateName!, templateBaseDirectory));
        var settings = new RenderSettings { Conformance = options.Conformance };
        var archive = Run(() => template.ResolveArchiving(settings, recordLabel: null));
        var outputPaths = OutputPathPlanner.Plan(records, options.OutputPath, options.NamePattern, _fileSystem);

        EnsureOutputPathsWritable(outputPaths, options.Force, _fileSystem);

        // Bind and validate every record before writing anything, so a bad record never leaves a partial batch.
        var bound = new BoundDocument[records.Count];
        for (var i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = i;
            bound[i] = Run(() => template.Bind(records[index], new RecordReference(index, null), culture: null, archive.Conformance));
        }

        // Write every PDF to a temporary file first and move them into place only when all of them are complete:
        // a failure or cancellation leaves neither partial files nor part of this batch behind, and existing outputs
        // untouched. Once the commit starts it runs to the end.
        using var staging = new StagedOutputFiles(_fileSystem, options.Force);
        for (var i = 0; i < bound.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteDocument(template, bound[i], settings, archive, new RecordReference(i, null), outputPaths[i], templateBaseDirectory, staging, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        staging.Commit();

        return new RenderResult(outputPaths);
    }

    public ValidationResult Validate(TemplateValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        try
        {
            EnsureMarkdownTemplateName(options.TemplateName);
        }
        catch (Exception ex)
        {
            return new ValidationResult(false, [ex.Message]);
        }

        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName, _fileSystem);

        DocumentTemplate template;
        IReadOnlyList<JsonElement> records;
        PdfConformance conformance;
        try
        {
            template = CreateTemplate(options.TemplateContent, options.TemplateName!, templateBaseDirectory);
            conformance = template
                .ResolveArchiving(new RenderSettings { Conformance = options.Conformance }, recordLabel: null)
                .Conformance;
            if (options.Records is null)
            {
                return ValidationResult.Success();
            }

            records = ResolveRecords(options.Records.Value);
        }
        catch (DocumentTemplateException ex)
        {
            return new ValidationResult(false, ex.Errors);
        }
        catch (Exception ex)
        {
            return ValidationResult.Failure(ex.Message);
        }

        var errors = new List<string>();
        for (var i = 0; i < records.Count; i++)
        {
            try
            {
                template.Bind(records[i], new RecordReference(i, null), culture: null, conformance);
            }
            catch (Exception ex)
            {
                // One entry per record, with all of that record's errors.
                errors.Add(ex.Message);
            }
        }

        return errors.Count == 0
            ? ValidationResult.Success()
            : new ValidationResult(false, errors);
    }

    private DocumentTemplate CreateTemplate(string content, string templateName, string? templateBaseDirectory)
    {
        return DocumentTemplate.Create(
            content,
            templateName,
            new FileSystemAssetProvider(_fileSystem, templateBaseDirectory));
    }

    private void WriteDocument(
        DocumentTemplate template,
        BoundDocument bound,
        RenderSettings settings,
        PdfArchiveOptions archive,
        RecordReference record,
        string outputPath,
        string? templateBaseDirectory,
        StagedOutputFiles staging,
        CancellationToken cancellationToken)
    {
        // Render before creating the file, so a layout error never creates one.
        var bytes = _renderer is null
            ? Run(() => template.RenderBound(bound, settings, archive, record, cancellationToken))
            : null;

        using var stream = staging.Create(outputPath);
        if (bytes is not null)
        {
            stream.Write(bytes);
        }
        else
        {
            _renderer!.Render(bound.Spec, stream, templateBaseDirectory);
        }
    }

    /// <summary>Template errors surface as <see cref="InvalidOperationException"/>, as before the library API.</summary>
    private static T Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (DocumentTemplateException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
    }

    private static IReadOnlyList<JsonElement> ResolveRecords(JsonElement records)
    {
        if (records.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException("Data payload root must be a JSON array.", nameof(records));
        }

        var resolved = new List<JsonElement>();

        foreach (var record in records.EnumerateArray())
        {
            if (record.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Each record in the data payload array must be a JSON object.", nameof(records));
            }

            resolved.Add(record.Clone());
        }

        if (resolved.Count == 0)
        {
            throw new ArgumentException("Data payload array must contain at least one record.", nameof(records));
        }

        return resolved;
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
            throw new ArgumentException(
                "Template name with .md or .markdown extension is required.",
                nameof(templateName));
        }

        var extension = Path.GetExtension(templateName);
        if (extension.Equals(".md", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Unsupported template format '{extension}'. Only Markdown templates (.md, .markdown) are supported.");
    }
}
