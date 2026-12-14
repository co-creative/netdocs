using System.Buffers.Binary;
using System.IO.Compression;

namespace Net.Code.Pdf.Templating.Rendering.Images;

/// <summary>
/// Rewrites the PNG variants that PdfPig 0.1.16's decoder can't read into an equivalent 8-bit, non-interlaced
/// indexed PNG: grayscale with 1, 2 or 4 bits per sample (interlaced or not) and interlaced indexed-colour images.
/// Grayscale levels become a gray palette and a grayscale <c>tRNS</c> key becomes a palette alpha entry, so pixels
/// and transparency are unchanged. Every other PNG is returned as is.
/// </summary>
internal static class PngNormalizer
{
    private const byte GrayscaleColorType = 0;
    private const byte IndexedColorType = 3;
    private const int HeaderEnd = 33; // signature (8) + IHDR length, type, data (13) and CRC

    private static readonly uint[] CrcTable = BuildCrcTable();

    // Adam7 passes: start column, start row, column step, row step.
    private static readonly (int X, int Y, int Dx, int Dy)[] Adam7 =
        [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];

    private static readonly (int X, int Y, int Dx, int Dy)[] SinglePass = [(0, 0, 1, 1)];

    /// <summary>True when <paramref name="png"/> is a PNG that <see cref="Normalize"/> rewrites.</summary>
    public static bool NeedsNormalization(ReadOnlySpan<byte> png)
    {
        if (png.Length < HeaderEnd || !png.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return false;
        }

        var bitDepth = png[24];
        var colorType = png[25];
        var interlaced = png[28] != 0;
        return (colorType == GrayscaleColorType && bitDepth < 8) || (colorType == IndexedColorType && interlaced);
    }

    /// <summary>
    /// Returns <paramref name="png"/> unchanged when PdfPig reads it, otherwise the rewritten image. Throws an
    /// <see cref="InvalidOperationException"/> naming <paramref name="label"/> when the image data is malformed.
    /// </summary>
    public static byte[] Normalize(byte[] png, string label)
    {
        ArgumentNullException.ThrowIfNull(png);

        if (!NeedsNormalization(png))
        {
            return png;
        }

        try
        {
            return Rewrite(png, label);
        }
        catch (InvalidDataException ex)
        {
            throw Invalid(label, ex.Message, ex);
        }
    }

    private static byte[] Rewrite(byte[] png, string label)
    {
        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        int bitDepth = png[24];
        var colorType = png[25];
        var interlace = png[28];

        if (width <= 0 || height <= 0)
        {
            throw Invalid(label, "the image has no pixels");
        }

        if (png[26] != 0 || png[27] != 0 || interlace > 1 || bitDepth is not (1 or 2 or 4 or 8) ||
            (colorType == GrayscaleColorType && bitDepth == 8))
        {
            throw Invalid(label, "the IHDR chunk has an unsupported combination of bit depth, compression, filter or interlace method");
        }

        if ((long)width * height > ImageInfo.MaxPixels)
        {
            throw new InvalidOperationException(ImageInfo.TooLargeMessage(label, width, height));
        }

        var passes = interlace == 1 ? Adam7 : SinglePass;
        var expectedLength = ScanlineBytes(width, height, bitDepth, passes);

        var chunks = ReadChunks(png, label);
        var (palette, alpha) = colorType == GrayscaleColorType
            ? GrayPalette(bitDepth, chunks.Transparency, label)
            : IndexedPalette(bitDepth, chunks.Palette, chunks.Transparency, label);

        var data = Inflate(chunks.ImageData, expectedLength);
        if (data.Length < expectedLength)
        {
            throw Invalid(label, "the image data is shorter than its size requires");
        }

        var pixels = DecodeIndices(data, width, height, bitDepth, passes, label);

        var entries = palette.Length / 3;
        foreach (var index in pixels)
        {
            if (index >= entries)
            {
                throw Invalid(label, $"palette index {index} is out of range (the palette has {entries} entries)");
            }
        }

        return Encode(width, height, pixels, palette, alpha);
    }

    private static PngChunks ReadChunks(byte[] png, string label)
    {
        byte[]? palette = null;
        byte[]? transparency = null;
        using var imageData = new MemoryStream();
        var offset = 8;

        while (true)
        {
            if (offset + 12 > png.Length)
            {
                throw Invalid(label, "the file ends before the IEND chunk");
            }

            var length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset, 4));
            if (length > (uint)(png.Length - offset - 12))
            {
                throw Invalid(label, "a chunk extends past the end of the file");
            }

            var type = png.AsSpan(offset + 4, 4);
            var data = png.AsSpan(offset + 8, (int)length);

            if (type.SequenceEqual("IEND"u8))
            {
                break;
            }

            if (type.SequenceEqual("PLTE"u8))
            {
                palette = data.ToArray();
            }
            else if (type.SequenceEqual("tRNS"u8))
            {
                transparency = data.ToArray();
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                imageData.Write(data);
            }

            offset += 12 + (int)length;
        }

        if (imageData.Length == 0)
        {
            throw Invalid(label, "the image has no IDAT chunk");
        }

        return new PngChunks(palette, transparency, imageData.ToArray());
    }

    private static (byte[] Palette, byte[]? Alpha) GrayPalette(int bitDepth, byte[]? transparency, string label)
    {
        var maximum = (1 << bitDepth) - 1;
        var palette = new byte[(maximum + 1) * 3];
        for (var level = 0; level <= maximum; level++)
        {
            var gray = (byte)(level * 255 / maximum);
            palette[level * 3] = gray;
            palette[(level * 3) + 1] = gray;
            palette[(level * 3) + 2] = gray;
        }

        if (transparency is null)
        {
            return (palette, null);
        }

        if (transparency.Length != 2)
        {
            throw Invalid(label, "the grayscale tRNS chunk must be 2 bytes long");
        }

        // The key is compared with the sample value; a key outside the sample range matches no pixel.
        var key = BinaryPrimitives.ReadUInt16BigEndian(transparency);
        if (key > maximum)
        {
            return (palette, null);
        }

        var alpha = new byte[key + 1];
        Array.Fill(alpha, (byte)255);
        alpha[key] = 0;
        return (palette, alpha);
    }

    private static (byte[] Palette, byte[]? Alpha) IndexedPalette(int bitDepth, byte[]? palette, byte[]? transparency, string label)
    {
        if (palette is null || palette.Length == 0 || palette.Length % 3 != 0 || palette.Length / 3 > (1 << bitDepth))
        {
            throw Invalid(label, "the PLTE chunk is missing or has an invalid length");
        }

        var entries = palette.Length / 3;
        var alpha = transparency is { Length: > 0 } ? transparency[..Math.Min(transparency.Length, entries)] : null;
        return (palette, alpha);
    }

    // The filtered scanline bytes the image needs: per pass, one filter byte plus the packed samples of each row.
    private static long ScanlineBytes(int width, int height, int bitDepth, (int X, int Y, int Dx, int Dy)[] passes)
    {
        var total = 0L;
        foreach (var (startX, startY, stepX, stepY) in passes)
        {
            var passWidth = (width - startX + stepX - 1) / stepX;
            var passHeight = (height - startY + stepY - 1) / stepY;
            if (passWidth > 0 && passHeight > 0)
            {
                total += passHeight * (1 + ((((long)passWidth * bitDepth) + 7) / 8));
            }
        }

        return total;
    }

    // Inflates at most expectedLength bytes, so a stream that expands far beyond the image (a "zip bomb") costs no
    // more than the image itself; data past the image is ignored, as other decoders do.
    private static byte[] Inflate(byte[] compressed, long expectedLength)
    {
        using var input = new MemoryStream(compressed);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        while (output.Length < expectedLength)
        {
            var read = zlib.Read(buffer, 0, (int)Math.Min(buffer.Length, expectedLength - output.Length));
            if (read == 0)
            {
                break;
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    // One byte per pixel: the gray level or palette index of a 1-sample-per-pixel image. The caller has checked that
    // data holds every scanline.
    private static byte[] DecodeIndices(byte[] data, int width, int height, int bitDepth, (int X, int Y, int Dx, int Dy)[] passes, string label)
    {
        var pixels = new byte[width * height];
        var mask = (1 << bitDepth) - 1;
        var position = 0;

        foreach (var (startX, startY, stepX, stepY) in passes)
        {
            var passWidth = (width - startX + stepX - 1) / stepX;
            var passHeight = (height - startY + stepY - 1) / stepY;
            if (passWidth <= 0 || passHeight <= 0)
            {
                continue;
            }

            var stride = (int)(((long)passWidth * bitDepth + 7) / 8);
            var previous = new byte[stride];
            var current = new byte[stride];

            for (var row = 0; row < passHeight; row++)
            {
                if (position + 1 + stride > data.Length)
                {
                    throw Invalid(label, "the image data is shorter than its size requires");
                }

                var filter = data[position];
                data.AsSpan(position + 1, stride).CopyTo(current);
                position += 1 + stride;
                Unfilter(filter, current, previous, label);

                var y = startY + (row * stepY);
                for (var column = 0; column < passWidth; column++)
                {
                    var bit = column * bitDepth;
                    var sample = (current[bit >> 3] >> (8 - bitDepth - (bit & 7))) & mask;
                    pixels[(y * width) + startX + (column * stepX)] = (byte)sample;
                }

                (previous, current) = (current, previous);
            }
        }

        return pixels;
    }

    // Reverses the PNG scanline filter; with one sample of at most 8 bits per pixel the filter unit is one byte.
    private static void Unfilter(byte filter, Span<byte> current, ReadOnlySpan<byte> previous, string label)
    {
        switch (filter)
        {
            case 0:
                break;
            case 1:
                for (var i = 1; i < current.Length; i++)
                {
                    current[i] += current[i - 1];
                }

                break;
            case 2:
                for (var i = 0; i < current.Length; i++)
                {
                    current[i] += previous[i];
                }

                break;
            case 3:
                for (var i = 0; i < current.Length; i++)
                {
                    var left = i > 0 ? current[i - 1] : 0;
                    current[i] += (byte)((left + previous[i]) / 2);
                }

                break;
            case 4:
                for (var i = 0; i < current.Length; i++)
                {
                    var left = i > 0 ? current[i - 1] : 0;
                    var upLeft = i > 0 ? previous[i - 1] : 0;
                    current[i] += (byte)Paeth(left, previous[i], upLeft);
                }

                break;
            default:
                throw Invalid(label, $"scanline filter type {filter} is not defined");
        }
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        var estimate = left + up - upLeft;
        var distanceLeft = Math.Abs(estimate - left);
        var distanceUp = Math.Abs(estimate - up);
        var distanceUpLeft = Math.Abs(estimate - upLeft);

        if (distanceLeft <= distanceUp && distanceLeft <= distanceUpLeft)
        {
            return left;
        }

        return distanceUp <= distanceUpLeft ? up : upLeft;
    }

    private static byte[] Encode(int width, int height, byte[] pixels, byte[] palette, byte[]? alpha)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = IndexedColorType;

        var scanlines = new byte[height * (width + 1)];
        for (var y = 0; y < height; y++)
        {
            pixels.AsSpan(y * width, width).CopyTo(scanlines.AsSpan((y * (width + 1)) + 1));
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(scanlines);
        }

        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(output, "IHDR"u8, header);
        WriteChunk(output, "PLTE"u8, palette);
        if (alpha is not null)
        {
            WriteChunk(output, "tRNS"u8, alpha);
        }

        WriteChunk(output, "IDAT"u8, compressed.ToArray());
        WriteChunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        output.Write(buffer);
        output.Write(type);
        output.Write(data);

        var crc = Crc(0xFFFFFFFFu, type);
        crc = Crc(crc, data) ^ 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(buffer, crc);
        output.Write(buffer);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var n = 0u; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    private static InvalidOperationException Invalid(string label, string reason, Exception? inner = null)
    {
        return new InvalidOperationException($"{label} is not a valid PNG image: {reason}.", inner);
    }

    private sealed record PngChunks(byte[]? Palette, byte[]? Transparency, byte[] ImageData);
}
