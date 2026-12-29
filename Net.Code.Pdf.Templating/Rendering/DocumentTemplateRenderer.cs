using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Renders a bound document to PDF in two phases: <see cref="LayoutEngine"/> places everything on pages, then
/// <see cref="PdfPainter"/> writes the pages with the library's own PDF writer. Fonts and images are read through the template file
/// system, relative to the asset base directory; the operating system's fonts are never used. Applications use
/// <see cref="DocumentTemplate"/>, which renders the same way from any <see cref="IAssetProvider"/>.
/// </summary>
internal sealed class DocumentTemplateRenderer : IDocumentTemplateRenderer
{
    internal const string DefaultTitle = "Generated Document";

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

        var images = new ImageStore(new AssetLoader(new FileSystemAssetProvider(_fileSystem, assetBaseDirectory)), keepsDataImages: true);
        output.Write(RenderToBytes(spec, images, _settings.CreationDate, PdfArchiveOptions.None, CancellationToken.None));
    }

    /// <summary>Lays out and paints one bound document; shared with <see cref="DocumentTemplate"/>.</summary>
    internal static byte[] RenderToBytes(
        DocumentTemplateSpec spec,
        ImageStore images,
        DateTimeOffset? creationDate,
        PdfArchiveOptions archive,
        CancellationToken cancellationToken)
    {
        return Render(spec, images, creationDate, archive, cancellationToken).Pdf;
    }

    /// <summary>Lays out and paints one bound document, and returns the layout that was painted with the PDF.</summary>
    internal static (byte[] Pdf, LaidOutDocument Layout) Render(
        DocumentTemplateSpec spec,
        ImageStore images,
        DateTimeOffset? creationDate,
        PdfArchiveOptions archive,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var resources = new DocumentResources(spec, images, archive.Conformance);
        var document = LayoutEngine.Layout(spec, resources, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        var title = string.IsNullOrWhiteSpace(spec.DocumentTitle) ? DefaultTitle : spec.DocumentTitle;
        var date = creationDate ?? PdfRenderSettings.DefaultCreationDate;
        return (PdfPainter.Paint(document, resources, title, date, archive, cancellationToken), document);
    }

    /// <summary>Lays out one bound document and paints it after the ones already in <paramref name="merged"/>.</summary>
    internal static void AddTo(PdfPainter.Merged merged, DocumentTemplateSpec spec, ImageStore images, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var resources = new DocumentResources(spec, images, PdfConformance.None);
        merged.Add(LayoutEngine.Layout(spec, resources, cancellationToken), resources, cancellationToken);
    }

    /// <summary>Lays out one bound document and writes its pages as SVG, and returns the layout with them.</summary>
    internal static (Svg.SvgDocument Svg, LaidOutDocument Layout) RenderSvg(
        DocumentTemplateSpec spec,
        ImageStore images,
        PdfConformance conformance,
        Svg.SvgPaintOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var resources = new DocumentResources(spec, images, conformance);
        var document = LayoutEngine.Layout(spec, resources, cancellationToken);
        return (Svg.SvgPainter.Paint(document, resources, options, cancellationToken), document);
    }

    /// <summary>Lays out one bound document without painting it.</summary>
    internal static LaidOutDocument Layout(
        DocumentTemplateSpec spec,
        ImageStore images,
        PdfConformance conformance,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var resources = new DocumentResources(spec, images, conformance);
        return LayoutEngine.Layout(spec, resources, cancellationToken);
    }
}
