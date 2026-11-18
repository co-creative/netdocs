using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Loads the fonts and images of one document through the template file system: declared TrueType files and
/// images relative to the template, standard fonts from PdfPig's built-in metrics. Each file is read once.
/// </summary>
internal sealed class DocumentResources : ILayoutResources
{
    private readonly ResolvedFontFamily _family;
    private readonly string? _baseDirectory;
    private readonly ITemplateFileSystem _fileSystem;
    private readonly Dictionary<FontStyle, IFontMetrics> _fontsByStyle = [];
    private readonly Dictionary<string, IFontMetrics> _fontsByPath = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LoadedImage> _images = new(StringComparer.Ordinal);

    public DocumentResources(DocumentTemplateSpec spec, string? baseDirectory, ITemplateFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(fileSystem);

        _family = FontRegistry.Resolve(spec.Theme?.FontName, spec.Fonts);
        _baseDirectory = baseDirectory;
        _fileSystem = fileSystem;
    }

    public IFontMetrics GetFont(FontStyle style)
    {
        if (_fontsByStyle.TryGetValue(style, out var cached))
        {
            return cached;
        }

        var metrics = _family.Declared is { } declared
            ? LoadTrueType(declared, style)
            : new StandardFontMetrics(FontRegistry.GetStandardFont(_family.Standard, style));

        _fontsByStyle[style] = metrics;
        return metrics;
    }

    public ImageInfo GetImage(string imagePath) => LoadImage(imagePath).Info;

    public byte[] GetImageBytes(string imagePath) => LoadImage(imagePath).Bytes;

    private IFontMetrics LoadTrueType(DocumentFontFamilySpec family, FontStyle style)
    {
        var rawPath = FontRegistry.GetFontPath(family, style);
        var fullPath = AssetPathResolver.ResolveFilePath(rawPath, _baseDirectory, $"fonts.{family.Name}", _fileSystem);

        // Styles that fall back to the same file share one embedded font.
        if (!_fontsByPath.TryGetValue(fullPath, out var metrics))
        {
            metrics = new TrueTypeFontMetrics(ReadAllBytes(fullPath), $"{family.Name} ({Path.GetFileName(rawPath)})");
            _fontsByPath[fullPath] = metrics;
        }

        return metrics;
    }

    private LoadedImage LoadImage(string imagePath)
    {
        if (_images.TryGetValue(imagePath, out var cached))
        {
            return cached;
        }

        var label = $"image '{imagePath}'";
        var fullPath = AssetPathResolver.ResolveFilePath(imagePath, _baseDirectory, label, _fileSystem);
        var bytes = ReadAllBytes(fullPath);
        var info = ImageInfo.Read(bytes, label);
        if (info.Format == ImageFormat.Png)
        {
            bytes = PngNormalizer.Normalize(bytes, label);
        }

        var image = new LoadedImage(bytes, info);

        _images[imagePath] = image;
        return image;
    }

    private byte[] ReadAllBytes(string fullPath)
    {
        using var stream = _fileSystem.OpenRead(fullPath);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private sealed record LoadedImage(byte[] Bytes, ImageInfo Info);
}
