using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Images.Svg;

namespace Net.Code.Pdf.Templating;

/// <summary>
/// The images read for one document, from the check of its record to the drawing, or for a run of documents. It lives as long as
/// the document or the run and not as long as the template, so the next one sees a replaced file. Not safe to share
/// between threads.
/// </summary>
/// <param name="assets">Where the images are read.</param>
/// <param name="keepsDataImages">
/// Whether images named by the record are kept too: true for one document. A run keeps only those the template names, so what it
/// holds doesn't grow with its records.
/// </param>
/// <param name="run">The images of the run this document is part of: those the template names are read and kept there.</param>
internal sealed class ImageStore(AssetLoader assets, bool keepsDataImages, ImageStore? run = null)
{
    private readonly Dictionary<string, StoredImage> _images = new(StringComparer.Ordinal);

    public AssetLoader Assets => assets;

    /// <summary>Reads an image for the check of a record, and keeps it for the drawing.</summary>
    /// <exception cref="InvalidOperationException">A path from data resolves outside the asset root.</exception>
    public StoredImage Read(string path, string label, bool fromData)
    {
        if (Kept(path) is { } kept)
        {
            // The template may name a file that the record may not.
            if (fromData)
            {
                assets.CheckDataPath(path, label);
            }

            return kept;
        }

        if (run is not null && !fromData)
        {
            return run.Read(path, label, fromData);
        }

        var image = new StoredImage(assets.ReadImage(path, label, fromData));
        if (keepsDataImages || !fromData)
        {
            _images[path] = image;
        }

        return image;
    }

    /// <summary>An image of a checked record, for the drawing: the kept one, or else read again.</summary>
    public StoredImage Get(string path) =>
        Kept(path) ?? new StoredImage(assets.ReadImage(path, "image"));

    private StoredImage? Kept(string path) => _images.TryGetValue(path, out var kept) ? kept : run?.Kept(path);
}

/// <summary>
/// An image file and what was read from it. A PNG or JPEG is decoded once, whichever documents use it. An SVG is converted for every
/// document, because its text is laid out in the fonts of that document.
/// </summary>
internal sealed class StoredImage(byte[] bytes)
{
    private ImageInfo? _info;
    private PdfImage? _image;

    public byte[] Bytes => bytes;

    /// <summary>The format and size; for an SVG also its drawing (<see cref="ImageInfo.Read"/>).</summary>
    public ImageInfo Info(string label, ISvgFonts? fonts = null)
    {
        if (_info is not null)
        {
            return _info;
        }

        var info = ImageInfo.Read(bytes, label, fonts);
        if (info.Format != ImageFormat.Svg)
        {
            _info = info;
        }

        return info;
    }

    /// <summary>The image for the PDF writer, for what <see cref="Info"/> returned.</summary>
    public IPaintedXObject Painted(ImageInfo info, string label) => info.Format switch
    {
        ImageFormat.Svg => info.Svg!,
        ImageFormat.Png => _image ??= PngImage.Create(bytes, label),
        _ => _image ??= JpegImage.Create(bytes, label),
    };
}
