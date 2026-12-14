using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Services;
using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.Commands;

/// <summary>
/// The <c>template render</c> and <c>template validate</c> commands. <see cref="NetPdfCommandLine"/> maps the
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
        CancellationToken cancellationToken = default)
    {
        try
        {
            var level = ParseConformance(conformance);
            var templatePath = NormalizeExistingPath(template, nameof(template));
            var assetRoot = NormalizeAssetRoot(assets);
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
                    Conformance: level,
                    AssetRoot: assetRoot),
                cancellationToken);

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

    public int Validate(string template, string? data = null, string? conformance = null, string? assets = null)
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

            if (result.IsValid)
            {
                Output.WriteLine("Template is valid.");
                return 0;
            }

            Error.WriteLine("Template validation failed:");
            foreach (var error in result.Errors)
            {
                Error.WriteLine($"- {error}");
            }

            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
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
