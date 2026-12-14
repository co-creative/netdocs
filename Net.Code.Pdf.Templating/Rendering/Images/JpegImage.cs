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

    public static PdfImage Create(byte[] jpeg, string label)
    {
        ArgumentNullException.ThrowIfNull(jpeg);

        var (frame, adobe) = ReadHeader(jpeg);
        if (frame is not var (precision, height, width, components) || width <= 0 || height <= 0)
        {
            throw new InvalidOperationException($"{label} is not a valid JPEG image.");
        }

        if (precision != 8)
        {
            throw new InvalidOperationException(
                $"{label} has {precision} bits per sample; only JPEG images with 8 bits per sample are supported.");
        }

        PdfObject colorSpace = components switch
        {
            1 => PdfName.Of("DeviceGray"),
            3 => PdfName.Of("DeviceRGB"),
            4 => PdfName.Of("DeviceCMYK"),
            _ => throw new InvalidOperationException(
                $"{label} has {components} colour components; only gray (1), RGB (3) and CMYK (4) JPEG images are supported.")
        };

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

    // Walks the marker segments up to the start of scan: the frame header (SOF0-SOF15 except DHT, JPG and DAC) gives
    // precision, size and component count; an APP14 segment starting with "Adobe" marks Adobe's colour conventions.
    // A frame header cut short after its component count is accepted, as ImageInfo does.
    private static ((int Precision, int Height, int Width, int Components)? Frame, bool Adobe) ReadHeader(ReadOnlySpan<byte> bytes)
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

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 2, 2));
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC && frame is null)
            {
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
}
