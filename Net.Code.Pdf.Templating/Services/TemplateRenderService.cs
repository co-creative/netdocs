using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Validation;

namespace Net.Code.Pdf.Templating.Services;

public interface ITemplateRenderService
{
    RenderResult Render(RenderOptions options);

    ValidationResult Validate(TemplateValidationOptions options);
}

public sealed class TemplateRenderService : ITemplateRenderService
{
    private readonly IDocumentTemplateRenderer _renderer;
    private readonly ITemplateFileSystem _fileSystem;

    public TemplateRenderService()
        : this(new DocumentTemplateRenderer(), new TemplateFileSystem())
    {
    }

    public TemplateRenderService(IDocumentTemplateRenderer renderer, ITemplateFileSystem fileSystem)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
    }

    public RenderResult Render(RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        EnsureMarkdownTemplateName(options.TemplateName);
        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName, _fileSystem);
        var records = ResolveRecords(options.Records);
        var compiler = new MarkdownTemplateDocumentCompiler(options.TemplateContent, options.TemplateName);
        var outputPaths = OutputPathPlanner.Plan(records, options.OutputPath, options.NamePattern, _fileSystem);

        EnsureOutputPathsWritable(outputPaths, options.Force, _fileSystem);

        for (var i = 0; i < records.Count; i++)
        {
            var record = records[i];
            var outputPath = outputPaths[i];

            var spec = RenderDocumentSpec(compiler, record, i);
            ValidateAssetPaths(spec, templateBaseDirectory, _fileSystem);

            var outputDirectory = _fileSystem.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                _fileSystem.CreateDirectory(outputDirectory);
            }

            using var stream = _fileSystem.OpenWrite(outputPath);
            _renderer.Render(spec, stream, templateBaseDirectory);
        }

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
        var errors = new List<string>();

        if (options.Records is null)
        {
            try
            {
                _ = new MarkdownTemplateDocumentCompiler(options.TemplateContent, options.TemplateName);
                return ValidationResult.Success();
            }
            catch (Exception ex)
            {
                return new ValidationResult(false, [ex.Message]);
            }
        }

        MarkdownTemplateDocumentCompiler compiler;
        try
        {
            compiler = new MarkdownTemplateDocumentCompiler(options.TemplateContent, options.TemplateName);
        }
        catch (Exception ex)
        {
            errors.Add(ex.Message);
            return new ValidationResult(false, errors);
        }

        IReadOnlyList<System.Text.Json.JsonElement> records;
        try
        {
            records = ResolveRecords(options.Records.Value);
        }
        catch (Exception ex)
        {
            errors.Add(ex.Message);
            return new ValidationResult(false, errors);
        }

        for (var i = 0; i < records.Count; i++)
        {
            try
            {
                var spec = RenderDocumentSpec(compiler, records[i], i);
                ValidateAssetPaths(spec, templateBaseDirectory, _fileSystem);
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
            }
        }

        return errors.Count == 0
            ? ValidationResult.Success()
            : new ValidationResult(false, errors);
    }

    private DocumentTemplateSpec RenderDocumentSpec(MarkdownTemplateDocumentCompiler compiler, System.Text.Json.JsonElement record, int index)
    {
        var spec = compiler.Compile(record, index);
        var validationErrors = DocumentTemplateSpecValidator.Validate(spec);

        if (validationErrors.Count != 0)
        {
            var errorText = string.Join(Environment.NewLine, validationErrors);
            throw new InvalidOperationException(
                $"Rendered document specification is invalid for record {index + 1}:{Environment.NewLine}{errorText}");
        }

        return spec;
    }

    private static IReadOnlyList<System.Text.Json.JsonElement> ResolveRecords(System.Text.Json.JsonElement records)
    {
        if (records.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            throw new ArgumentException("Data payload root must be a JSON array.", nameof(records));
        }

        var resolved = new List<System.Text.Json.JsonElement>();

        foreach (var record in records.EnumerateArray())
        {
            if (record.ValueKind != System.Text.Json.JsonValueKind.Object)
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

    private static void ValidateAssetPaths(
        DocumentTemplateSpec spec,
        string? templateBaseDirectory,
        ITemplateFileSystem fileSystem)
    {
        for (var blockIndex = 0; blockIndex < spec.Blocks.Count; blockIndex++)
        {
            var block = spec.Blocks[blockIndex];
            if (!block.Type.Equals(DocumentBlockTypes.Image, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AssetPathResolver.ResolveFilePath(
                block.ImagePath ?? string.Empty,
                templateBaseDirectory,
                $"blocks[{blockIndex}].imagePath",
                fileSystem);
        }
    }
}
