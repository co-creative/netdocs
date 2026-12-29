using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Images.Svg;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Validation;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>
/// Loads the fonts and images of one document through the template's assets: declared TrueType files and images
/// (or <c>data:</c> URI images), standard fonts from the Adobe Core14 metrics tables. Each asset is read once.
/// </summary>
internal sealed class DocumentResources : ILayoutResources, ISvgFonts
{
    private readonly ResolvedFontFamily _family;
    private readonly ResolvedFontFamily _codeFamily;
    private readonly IReadOnlyList<DocumentFontFamilySpec> _declared;
    private readonly ResolvedFontFamily[] _fallbacks;
    private readonly Dictionary<string, ResolvedFontFamily> _families = new(StringComparer.OrdinalIgnoreCase);
    private readonly AssetLoader _assets;
    private readonly PdfConformance _conformance;
    private readonly Dictionary<FontStyle, IFontMetrics> _fontsByStyle = [];
    private readonly Dictionary<StandardFont, IFontMetrics> _standardFonts = [];
    private readonly Dictionary<string, (TrueTypeFontMetrics Plain, TrueTypeFontMetrics WithLigatures)> _fontsByPath = new(StringComparer.Ordinal);
    private readonly bool _ligatures;
    private readonly bool _kernStandardFonts;
    private readonly Dictionary<string, LoadedImage> _images = new(StringComparer.Ordinal);

    public DocumentResources(DocumentTemplateSpec spec, AssetLoader assets, PdfConformance conformance)
    {
        ArgumentNullException.ThrowIfNull(spec);

        _family = FontRegistry.Resolve(spec.Theme?.FontName, spec.Fonts);
        _codeFamily = FontRegistry.TryResolveCode(spec.Theme?.CodeFontName, spec.Fonts, out var code)
            ? code
            : throw new InvalidOperationException(FontRegistry.UnknownFontMessage(spec.Theme!.CodeFontName!, "theme.codeFontName"));
        _declared = spec.Fonts;
        _fallbacks = [.. (spec.Theme?.FallbackFonts ?? []).Select(name => FontRegistry.Resolve(name, spec.Fonts))];
        _assets = assets ?? throw new ArgumentNullException(nameof(assets));
        _conformance = conformance;
        _ligatures = spec.Theme?.Ligatures == true;
        _kernStandardFonts = spec.Theme?.KernStandardFonts == true;
    }

    public IFontMetrics GetFont(FontStyle style)
    {
        if (_fontsByStyle.TryGetValue(style, out var cached))
        {
            return cached;
        }

        var family = style.Fallback > 0 ? _fallbacks[style.Fallback - 1]
            : style.Code ? _codeFamily
            : style.Family is { } name ? Family(name)
            : _family;
        var metrics = family.Declared is { } declared
            ? LoadTrueType(declared, style)
            : GetStandardFont(FontRegistry.GetStandardFont(family.Standard, style));

        _fontsByStyle[style] = metrics;
        return metrics;
    }

    public bool HasFallbacks => _fallbacks.Length > 0;

    public FontStyle? Fallback(FontStyle style, int codePoint)
    {
        for (var i = 1; i <= _fallbacks.Length; i++)
        {
            var fallback = style with { Fallback = i };
            if (GetFont(fallback).CanRender(codePoint))
            {
                return fallback;
            }
        }

        return null;
    }

    public IReadOnlyList<(IFontMetrics Face, string Text)> Faces(string? families, bool bold, bool italic, string text)
    {
        // The first declared family of the list, else the body font: generic names and fonts that aren't declared
        // (sans-serif, Arial) don't fail, as a browser falls back too.
        var family = (families ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.Trim('"', '\''))
            .Select(name => _declared.FirstOrDefault(declared => declared.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name)
            .FirstOrDefault(name => name is not null);
        var style = new FontStyle(bold, italic, Family: family);
        var span = new StyledText(text, style);
        IReadOnlyList<StyledText> pieces = HasFallbacks ? TextLayouter.SplitByFace([span], GetFont, Fallback) : [span];
        return [.. pieces.Select(piece => (GetFont(piece.Style), piece.Text))];
    }

    // A family a style names (validated with the template, so it resolves).
    private ResolvedFontFamily Family(string name)
    {
        if (!_families.TryGetValue(name, out var family))
        {
            family = FontRegistry.Resolve(name, _declared);
            _families[name] = family;
        }

        return family;
    }

    public ImageInfo GetImage(string imagePath) => LoadImage(imagePath).Info;

    /// <summary>The image prepared for the PDF writer.</summary>
    public IPaintedXObject GetPdfImage(string imagePath) => LoadImage(imagePath).Image;

    /// <summary>The image's file and what was read from it, for the SVG pages.</summary>
    public (ImageInfo Info, byte[] Bytes) GetImageData(string imagePath)
    {
        var image = LoadImage(imagePath);
        return (image.Info, image.Bytes);
    }

    // A standard font used by the body and the code family alike is one font in the PDF.
    private IFontMetrics GetStandardFont(StandardFont font)
    {
        if (!_standardFonts.TryGetValue(font, out var metrics))
        {
            metrics = new StandardFontMetrics(font, _kernStandardFonts);
            _standardFonts[font] = metrics;
        }

        return metrics;
    }

    private IFontMetrics LoadTrueType(DocumentFontFamilySpec family, FontStyle style)
    {
        var rawPath = FontRegistry.GetFontPath(family, style);

        // Styles that fall back to the same file share one embedded font.
        if (!_fontsByPath.TryGetValue(rawPath, out var metrics))
        {
            var displayName = $"{family.Name} ({Path.GetFileName(rawPath)})";
            var plain = new TrueTypeFontMetrics(_assets.ReadFont(rawPath, $"fonts.{family.Name}", displayName), displayName);
            metrics = (plain, _ligatures ? plain.WithLigatures() : plain);
            _fontsByPath[rawPath] = metrics;
        }

        // Code shows every character by itself.
        return style.Code ? metrics.Plain : metrics.WithLigatures;
    }

    private LoadedImage LoadImage(string imagePath)
    {
        if (_images.TryGetValue(imagePath, out var cached))
        {
            return cached;
        }

        var label = $"image '{AssetLoader.Describe(imagePath)}'";
        var bytes = _assets.ReadImage(imagePath, "image");
        var info = ImageInfo.Read(bytes, label, this);
        if (ArchivingValidator.ValidateImage(_conformance, info, label) is { } error)
        {
            throw new InvalidOperationException(error);
        }

        IPaintedXObject pdfImage = info.Format switch
        {
            ImageFormat.Svg => info.Svg!,
            ImageFormat.Png => PngImage.Create(bytes, label),
            _ => JpegImage.Create(bytes, label),
        };
        var image = new LoadedImage(pdfImage, info, bytes);

        _images[imagePath] = image;
        return image;
    }

    private sealed record LoadedImage(IPaintedXObject Image, ImageInfo Info, byte[] Bytes);
}
