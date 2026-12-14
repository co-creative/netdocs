using System.Buffers.Binary;
using System.Globalization;

namespace Net.Code.Pdf.Templating.Rendering.Images;

internal enum ImageFormat
{
    Png,
    Jpeg
}

/// <summary>
/// Format, pixel size and colour components of a PNG or JPEG image, read from its header. <see cref="Components"/>
/// is the JPEG frame's component count (1 gray, 3 YCbCr/RGB, 4 CMYK/YCCK) or the PNG colour type's sample count.
/// </summary>
internal sealed record ImageInfo(ImageFormat Format, int WidthPixels, int HeightPixels, int Components)
{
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

    /// <summary>Reads the format and pixel size; throws when the bytes are not a well-formed PNG or JPEG header.</summary>
    public static ImageInfo Read(ReadOnlySpan<byte> bytes, string label)
    {
        if (!TryDetectFormat(bytes, out var format))
        {
            throw new InvalidOperationException(UnsupportedFormatMessage(label));
        }

        var header = format == ImageFormat.Png ? ReadPngHeader(bytes) : ReadJpegHeader(bytes);
        if (header is not var (width, height, components) || width <= 0 || height <= 0)
        {
            throw new InvalidOperationException($"{label} is not a valid {format.ToString().ToUpperInvariant()} image.");
        }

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
        return $"{label} is not a PNG or JPEG image; only PNG and JPEG images are supported.";
    }

    // PNG: signature (8 bytes), then the IHDR chunk: length (4), type (4), width (4), height (4), big-endian, bit
    // depth (1), colour type (1).
    private static (int Width, int Height, int Components)? ReadPngHeader(ReadOnlySpan<byte> bytes)
    {
        const int ihdrDataOffset = 16;
        if (bytes.Length < ihdrDataOffset + 10 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(ihdrDataOffset, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(ihdrDataOffset + 4, 4));
        int? components = bytes[ihdrDataOffset + 9] switch
        {
            0 or 3 => 1, // grayscale, indexed
            2 => 3, // RGB
            4 => 2, // grayscale and alpha
            6 => 4, // RGB and alpha
            _ => null
        };

        return components is { } count ? (width, height, count) : null;
    }

    // JPEG: walk the marker segments until a start-of-frame (SOF0-SOF15 except DHT, JPG and DAC).
    // The frame header: length (2), precision (1), height (2), width (2), component count (1).
    private static (int Width, int Height, int Components)? ReadJpegHeader(ReadOnlySpan<byte> bytes)
    {
        var offset = 2;
        while (offset + 4 <= bytes.Length)
        {
            if (bytes[offset] != 0xFF)
            {
                return null;
            }

            var marker = bytes[offset + 1];
            if (marker == 0xFF)
            {
                offset++;
                continue;
            }

            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                offset += 2;
                continue;
            }

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 2, 2));
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                if (offset + 10 > bytes.Length)
                {
                    return null;
                }

                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 5, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 7, 2));
                return (width, height, bytes[offset + 9]);
            }

            if (marker is 0xD9 or 0xDA || segmentLength < 2)
            {
                return null;
            }

            offset += 2 + segmentLength;
        }

        return null;
    }
}
