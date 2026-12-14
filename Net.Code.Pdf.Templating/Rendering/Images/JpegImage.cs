using System.Buffers.Binary;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering.Images;

/// <summary>
/// A JPEG embedded as is with <c>/DCTDecode</c>. The colour space follows the frame's component count: 1 is
/// DeviceGray, 3 DeviceRGB and 4 DeviceCMYK. Adobe applications write CMYK JPEGs inverted and mark them with an
/// APP14 "Adobe" segment; such an image gets <c>/Decode [1 0 1 0 1 0 1 0]</c>, as other PDF writers and readers do.
/// </summary>
internal static class JpegImage
{
    private const byte StartOfScan = 0xDA;
    private const byte EndOfImage = 0xD9;
    private const byte AdobeSegment = 0xEE;
    private const byte DefineHierarchicalProgression = 0xDE;

    public static PdfImage Create(byte[] jpeg, string label)
    {
        ArgumentNullException.ThrowIfNull(jpeg);

        var (_, width, height, components, adobe) = ReadHeader(jpeg, label);
        var colorSpace = PdfName.Of(components switch
        {
            1 => "DeviceGray",
            3 => "DeviceRGB",
            _ => "DeviceCMYK"
        });

        var decode = components == 4 && adobe ? PdfArray.Of(1, 0, 1, 0, 1, 0, 1, 0) : null;
        return new PdfImage(
            PdfImage.HashOf(jpeg),
            width,
            height,
            colorSpace,
            jpeg,
            PdfName.Of("DCTDecode"),
            decode: decode);
    }

    /// <summary>
    /// Reads the frame header that validation (<see cref="ImageInfo.Read"/>) and embedding share. Throws an
    /// <see cref="InvalidOperationException"/> naming <paramref name="label"/> when there is no frame header, the image
    /// has no pixels, or embedding would not display it: only baseline (SOF0), extended (SOF1) and progressive (SOF2)
    /// Huffman coding (not lossless, hierarchical or arithmetic), 8 bits per sample, and 1, 3 or 4 components.
    /// </summary>
    public static JpegHeader ReadHeader(ReadOnlySpan<byte> bytes, string label)
    {
        var (frame, adobe) = ReadSegments(bytes, label);
        if (frame is not var (precision, height, width, components) || width <= 0 || height <= 0)
        {
            throw new InvalidOperationException($"{label} is not a valid JPEG image.");
        }

        if (precision != 8)
        {
            throw new InvalidOperationException(
                $"{label} has {precision} bits per sample; only JPEG images with 8 bits per sample are supported.");
        }

        if (components is not (1 or 3 or 4))
        {
            throw new InvalidOperationException(
                $"{label} has {components} colour components; only gray (1), RGB (3) and CMYK (4) JPEG images are supported.");
        }

        return new JpegHeader(precision, width, height, components, adobe);
    }

    // Walks the marker segments up to the start of scan: the frame header (SOF0-SOF15 except DHT, JPG and DAC) gives
    // precision, size and component count; an APP14 segment starting with "Adobe" marks Adobe's colour conventions.
    // A frame header cut short after its component count is accepted.
    private static ((int Precision, int Height, int Width, int Components)? Frame, bool Adobe) ReadSegments(ReadOnlySpan<byte> bytes, string label)
    {
        (int, int, int, int)? frame = null;
        var adobe = false;
        var offset = 2;
        while (offset + 4 <= bytes.Length && bytes[offset] == 0xFF)
        {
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

            if (marker is StartOfScan or EndOfImage)
            {
                break;
            }

            if (marker == DefineHierarchicalProgression)
            {
                throw UnsupportedCodingProcess(label, "hierarchical");
            }

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 2, 2));
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC && frame is null)
            {
                if (marker is not (0xC0 or 0xC1 or 0xC2))
                {
                    throw UnsupportedCodingProcess(label, $"SOF{marker - 0xC0}, {CodingProcess(marker)}");
                }

                if (offset + 10 > bytes.Length)
                {
                    break;
                }

                frame = (
                    bytes[offset + 4],
                    BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 5, 2)),
                    BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 7, 2)),
                    bytes[offset + 9]);
            }
            else if (marker == AdobeSegment && segmentLength >= 7 && offset + 9 <= bytes.Length &&
                bytes.Slice(offset + 4, 5).SequenceEqual("Adobe"u8))
            {
                adobe = true;
            }

            if (segmentLength < 2)
            {
                break;
            }

            offset += 2 + segmentLength;
        }

        return (frame, adobe);
    }

    private static string CodingProcess(byte marker)
    {
        return marker switch
        {
            0xC3 => "lossless",
            0xC5 or 0xC6 or 0xC7 or 0xCD or 0xCE or 0xCF => "hierarchical",
            _ => "arithmetic-coded"
        };
    }

    private static InvalidOperationException UnsupportedCodingProcess(string label, string process)
    {
        return new InvalidOperationException(
            $"{label} uses an unsupported JPEG coding process ({process}); only baseline, extended and progressive Huffman-coded JPEG images are supported.");
    }
}

/// <summary>The JPEG frame header: sample precision, pixel size, component count and whether an APP14 "Adobe" segment precedes it.</summary>
internal readonly record struct JpegHeader(int Precision, int Width, int Height, int Components, bool Adobe);
