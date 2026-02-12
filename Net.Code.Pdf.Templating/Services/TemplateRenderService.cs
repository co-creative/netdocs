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
    private readonly ScribanTemplateProcessor _templateProcessor = new();
    private readonly DocumentTemplateRenderer _renderer = new();

    public RenderResult Render(RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName);
        var records = ResolveRecords(options.Records);
        var template = _templateProcessor.Parse(options.TemplateContent, options.TemplateName);
        var outputPaths = OutputPathPlanner.Plan(records, options.OutputPath, options.NamePattern);

        EnsureOutputPathsWritable(outputPaths, options.Force);

        for (var i = 0; i < records.Count; i++)
        {
            var record = records[i];
            var outputPath = outputPaths[i];

            var spec = RenderDocumentSpec(template, record, i);
            ValidateAssetPaths(spec, templateBaseDirectory);

            var outputDirectory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            using var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
            _renderer.Render(spec, stream, templateBaseDirectory);
        }

        return new RenderResult(outputPaths);
    }

    public ValidationResult Validate(TemplateValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var templateBaseDirectory = ResolveTemplateBaseDirectory(options.TemplateName);
        var errors = new List<string>();

        Scriban.Template? template = null;

        try
        {
            template = _templateProcessor.Parse(options.TemplateContent, options.TemplateName);
        }
        catch (Exception ex)
        {
            errors.Add(ex.Message);
            return new ValidationResult(false, errors);
        }

        if (options.Records is null)
        {
            return ValidationResult.Success();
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
                var spec = RenderDocumentSpec(template, records[i], i);
                ValidateAssetPaths(spec, templateBaseDirectory);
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

    private DocumentTemplateSpec RenderDocumentSpec(Scriban.Template template, System.Text.Json.JsonElement record, int index)
    {
        var specJson = _templateProcessor.Render(template, record, index);
        var spec = DocumentTemplateSpecParser.Parse(specJson);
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

    private static void EnsureOutputPathsWritable(IReadOnlyList<string> outputPaths, bool force)
    {
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var outputPath in outputPaths)
        {
            var fullPath = Path.GetFullPath(outputPath);

            if (!unique.Add(fullPath))
            {
                throw new InvalidOperationException($"Duplicate output path is not allowed: '{fullPath}'.");
            }

            if (!force && File.Exists(fullPath))
            {
                throw new IOException($"Output file already exists: '{fullPath}'. Use --force to overwrite.");
            }
        }
    }

    private static string? ResolveTemplateBaseDirectory(string? templateName)
    {
        if (string.IsNullOrWhiteSpace(templateName))
        {
            return null;
        }

        var fullPath = Path.GetFullPath(templateName);
        return Path.GetDirectoryName(fullPath);
    }

    private static void ValidateAssetPaths(DocumentTemplateSpec spec, string? templateBaseDirectory)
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
                $"blocks[{blockIndex}].imagePath");
        }
    }
}
