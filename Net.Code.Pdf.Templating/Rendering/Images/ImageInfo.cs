using System.Globalization;
using Net.Code.Pdf.Templating.Rendering.Images.Svg;

namespace Net.Code.Pdf.Templating.Rendering.Images;

internal enum ImageFormat
{
    Png,
    Jpeg,
    Svg
}

/// <summary>
/// Format, pixel size and colour components of a PNG or JPEG image, read from its header, or of an SVG image.
/// <see cref="Components"/> is the JPEG frame's component count (1 gray, 3 YCbCr/RGB, 4 CMYK/YCCK) or the PNG
/// colour type's sample count (0 for SVG). <see cref="NaturalWidth"/> and <see cref="NaturalHeight"/> are the size
/// in points without a declared size: one point per pixel for PNG and JPEG, the SVG's own size for SVG.
/// </summary>
internal sealed record ImageInfo(ImageFormat Format, int WidthPixels, int HeightPixels, int Components)
{
    public double NaturalWidth { get; init; } = WidthPixels;

    public double NaturalHeight { get; init; } = HeightPixels;

    /// <summary>The converted drawing of an SVG image, so that it is parsed once.</summary>
    public SvgImage? Svg { get; init; }

    /// <summary>The number of leading bytes <see cref="TryDetectFormat"/> needs.</summary>
    public const int SignatureLength = 8;

    /// <summary>
    /// The largest image, in pixels (50 megapixels), that is read: decoding is bounded by this before anything is
    /// allocated, so a small file that claims a huge size is rejected instead of exhausting memory.
    /// </summary>
    public const long MaxPixels = 50_000_000;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool TryDetectFormat(ReadOnlySpan<byte> header, out ImageFormat format)
    {
        if (header.StartsWith(PngSignature))
        {
            format = ImageFormat.Png;
            return true;
        }

        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            format = ImageFormat.Jpeg;
            return true;
        }

        format = default;
        return false;
    }

    /// <summary>
    /// Reads the format and size; throws when the bytes are not a well-formed PNG or JPEG header, or an SVG image this
    /// library can draw (an SVG is parsed and converted completely; its text laid out in <paramref name="fonts"/>,
    /// or only checked without them).
    /// </summary>
    public static ImageInfo Read(byte[] bytes, string label, ISvgFonts? fonts = null)
    {
        if (!TryDetectFormat(bytes, out _) && SvgDocument.LooksLikeSvg(bytes))
        {
            var svg = SvgImage.Create(bytes, label, fonts);
            return new ImageInfo(ImageFormat.Svg, (int)Math.Ceiling(svg.BoxWidth), (int)Math.Ceiling(svg.BoxHeight), 0)
            {
                NaturalWidth = svg.BoxWidth,
                NaturalHeight = svg.BoxHeight,
                Svg = svg,
            };
        }

        if (!TryDetectFormat(bytes, out var format))
        {
            throw new InvalidOperationException(UnsupportedFormatMessage(label));
        }

        var (width, height, components) = format == ImageFormat.Png ? ReadPngHeader(bytes, label) : ReadJpegHeader(bytes, label);
        if ((long)width * height > MaxPixels)
        {
            throw new InvalidOperationException(TooLargeMessage(label, width, height));
        }

        return new ImageInfo(format, width, height, components);
    }

    public static string TooLargeMessage(string label, long width, long height)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{label} is {width} x {height} pixels; images may have at most {MaxPixels} pixels (50 megapixels).");
    }

    public static string UnsupportedFormatMessage(string label)
    {
        return $"{label} is not a PNG, JPEG or SVG image; only PNG, JPEG and SVG images are supported.";
    }

    // PNG and JPEG: the header checks embedding makes, so that validation rejects what rendering would.
    private static (int Width, int Height, int Components) ReadPngHeader(ReadOnlySpan<byte> bytes, string label)
    {
        var header = PngImage.ReadHeader(bytes, label);
        return (header.Width, header.Height, header.Channels);
    }

    private static (int Width, int Height, int Components) ReadJpegHeader(ReadOnlySpan<byte> bytes, string label)
    {
        var header = JpegImage.ReadHeader(bytes, label);
        return (header.Width, header.Height, header.Components);
    }
}
