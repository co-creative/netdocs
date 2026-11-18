using System.Buffers.Binary;

namespace Net.Code.Pdf.Templating.Rendering.Images;

internal enum ImageFormat
{
    Png,
    Jpeg
}

/// <summary>Format and pixel size of a PNG or JPEG image, read from its header.</summary>
internal sealed record ImageInfo(ImageFormat Format, int WidthPixels, int HeightPixels)
{
    /// <summary>The number of leading bytes <see cref="TryDetectFormat"/> needs.</summary>
    public const int SignatureLength = 8;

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

        var size = format == ImageFormat.Png ? ReadPngSize(bytes) : ReadJpegSize(bytes);
        if (size is not var (width, height) || width <= 0 || height <= 0)
        {
            throw new InvalidOperationException($"{label} is not a valid {format.ToString().ToUpperInvariant()} image.");
        }

        return new ImageInfo(format, width, height);
    }

    public static string UnsupportedFormatMessage(string label)
    {
        return $"{label} is not a PNG or JPEG image; only PNG and JPEG images are supported.";
    }

    // PNG: signature (8 bytes), then the IHDR chunk: length (4), type (4), width (4), height (4), big-endian.
    private static (int Width, int Height)? ReadPngSize(ReadOnlySpan<byte> bytes)
    {
        const int ihdrDataOffset = 16;
        if (bytes.Length < ihdrDataOffset + 8 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(ihdrDataOffset, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(ihdrDataOffset + 4, 4));
        return (width, height);
    }

    // JPEG: walk the marker segments until a start-of-frame (SOF0-SOF15 except DHT, JPG and DAC).
    private static (int Width, int Height)? ReadJpegSize(ReadOnlySpan<byte> bytes)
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
                if (offset + 9 > bytes.Length)
                {
                    return null;
                }

                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 5, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 7, 2));
                return (width, height);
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
