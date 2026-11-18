using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Renders a bound document to PDF in two phases: <see cref="LayoutEngine"/> places everything on pages, then
/// <see cref="PdfPigPainter"/> writes the pages with PdfPig. Fonts and images are read through the template file
/// system, relative to the asset base directory; the operating system's fonts are never used.
/// </summary>
public sealed class DocumentTemplateRenderer : IDocumentTemplateRenderer
{
    private const string DefaultTitle = "Generated Document";

    private readonly ITemplateFileSystem _fileSystem;
    private readonly PdfRenderSettings _settings;

    public DocumentTemplateRenderer()
        : this(new TemplateFileSystem())
    {
    }

    public DocumentTemplateRenderer(ITemplateFileSystem fileSystem, PdfRenderSettings? settings = null)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _settings = settings ?? new PdfRenderSettings();
    }

    public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(output);

        var resources = new DocumentResources(spec, assetBaseDirectory, _fileSystem);
        var document = LayoutEngine.Layout(spec, resources);
        var title = string.IsNullOrWhiteSpace(spec.DocumentTitle) ? DefaultTitle : spec.DocumentTitle;
        var creationDate = _settings.CreationDate ?? PdfRenderSettings.DefaultCreationDate;

        var bytes = PdfPigPainter.Paint(document, resources, title, creationDate);
        output.Write(bytes);
    }
}
