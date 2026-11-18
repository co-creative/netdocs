using System.Text.Json;
using Cocona;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Services;
using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.Commands;

public sealed class TemplateCommands
{
    private readonly ITemplateRenderService _templateService = new TemplateRenderService();

    [Command("render", Description = "Render one or more PDFs from a template and JSON array data payload.")]
    public int Render(
        [Option("template", Description = "Template file path.")] string template,
        [Option("data", Description = "Data JSON array file path or '-' for STDIN.")] string data,
        [Option("output", Description = "Output PDF file path (single record) or output directory (multiple records).")]
            string output,
        [Option("name", Description = "Output file name pattern for multiple records, e.g. '{invoiceNo}.pdf'.")]
            string? name = null,
        [Option("force", Description = "Overwrite output files when they already exist.")] bool force = false,
        [Option("conformance", Description = "PDF/A conformance level of every output file: pdfa-2b, pdfa-3b or none (overrides the template's conformance).")]
            string? conformance = null)
    {
        try
        {
            var level = ParseConformance(conformance);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var templateContent = File.ReadAllText(templatePath);
            var records = LoadJsonPayload(data);

            var result = _templateService.Render(
                new RenderOptions(
                    TemplateContent: templateContent,
                    TemplateName: templatePath,
                    Records: records,
                    OutputPath: output,
                    NamePattern: name,
                    Force: force,
                    Conformance: level));

            Console.WriteLine($"Created {result.WrittenFiles.Count} file(s):");
            foreach (var path in result.WrittenFiles)
            {
                Console.WriteLine(path);
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    [Command("validate", Description = "Validate a template, optionally against sample JSON array data.")]
    public int Validate(
        [Option("template", Description = "Template file path.")] string template,
        [Option("data", Description = "Optional data JSON array file path or '-' for STDIN.")] string? data = null,
        [Option("conformance", Description = "Also check that the template can be rendered as pdfa-2b or pdfa-3b.")]
            string? conformance = null)
    {
        try
        {
            var level = ParseConformance(conformance);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var templateContent = File.ReadAllText(templatePath);
            JsonElement? payload = string.IsNullOrWhiteSpace(data) ? null : LoadJsonPayload(data);

            var result = _templateService.Validate(
                new TemplateValidationOptions(
                    TemplateContent: templateContent,
                    TemplateName: templatePath,
                    Records: payload,
                    Conformance: level));

            if (result.IsValid)
            {
                Console.WriteLine("Template is valid.");
                return 0;
            }

            Console.Error.WriteLine("Template validation failed:");
            foreach (var error in result.Errors)
            {
                Console.Error.WriteLine($"- {error}");
            }

            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static PdfConformance? ParseConformance(string? conformance)
    {
        return conformance is null ? null : PdfConformanceNames.Parse(conformance);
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

    private static JsonElement LoadJsonPayload(string data)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            throw new ArgumentException("Data source is required.", nameof(data));
        }

        string json;

        if (data == "-")
        {
            json = Console.In.ReadToEnd();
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
