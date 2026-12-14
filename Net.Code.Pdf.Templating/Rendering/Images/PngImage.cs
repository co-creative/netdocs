using System.Buffers.Binary;
using System.IO.Compression;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.Templating.Rendering.Images;

/// <summary>
/// A PNG prepared for PDF. Non-interlaced 8-bit grayscale, RGB and indexed images without transparency keep their
/// compressed image data: PNG's zlib stream with its per-row filters is exactly <c>/FlateDecode</c> with
/// <c>/Predictor 15</c>, so the pixels are never decoded. The data is only inflated once, a row at a time and
/// without being kept, to check that it holds every row, that every row's filter type is defined and, for a palette
/// with fewer than 256 entries, that every index is in the palette (which needs the rows unfiltered). Every other image (alpha channel, <c>tRNS</c> transparency, 16 bits, 1, 2 or 4
/// bits, Adam7 interlacing) is decoded to 8-bit gray, RGB or palette indices plus, when any pixel is not fully
/// opaque, an 8-bit soft mask. 16-bit samples keep their high byte; a 16-bit transparent colour is compared on all
/// 16 bits. Decoding is bounded: at most <see cref="ImageInfo.MaxPixels"/> pixels and only as much inflated data as
/// the image needs.
/// </summary>
internal static class PngImage
{
    private const byte Grayscale = 0;
    private const byte Truecolor = 2;
    private const byte Indexed = 3;
    private const byte GrayscaleAlpha = 4;
    private const byte TruecolorAlpha = 6;

    // Adam7 passes: start column, start row, column step, row step.
    private static readonly (int X, int Y, int Dx, int Dy)[] Adam7 =
        [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];

    private static readonly (int X, int Y, int Dx, int Dy)[] SinglePass = [(0, 0, 1, 1)];

    /// <summary>
    /// Prepares <paramref name="png"/>; throws an <see cref="InvalidOperationException"/> naming
    /// <paramref name="label"/> when the image is malformed or too large.
    /// </summary>
    public static PdfImage Create(byte[] png, string label)
    {
        ArgumentNullException.ThrowIfNull(png);

        try
        {
            return CreateCore(png, label);
        }
        catch (InvalidDataException ex)
        {
            throw Invalid(label, ex.Message, ex);
        }
    }

    /// <summary>Whether the image data is embedded without decoding (8-bit, non-interlaced, no transparency).</summary>
    public static bool IsPassThrough(byte bitDepth, byte colorType, byte interlace, bool hasTransparency)
    {
        return bitDepth == 8 && interlace == 0 && !hasTransparency && colorType is Grayscale or Truecolor or Indexed;
    }

    /// <summary>
    /// Reads and checks the IHDR chunk, for validation (<see cref="ImageInfo.Read"/>) and embedding alike: size,
    /// colour type and bit depth combination, compression, filter and interlace method. Needs only the signature and
    /// the IHDR data; throws an <see cref="InvalidOperationException"/> naming <paramref name="label"/>.
    /// </summary>
    public static PngHeader ReadHeader(ReadOnlySpan<byte> png, string label)
    {
        const int ihdrDataOffset = 16;
        if (png.Length < ihdrDataOffset + 13 || !png.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            throw Invalid(label, "the IHDR chunk is missing");
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(png.Slice(ihdrDataOffset, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.Slice(ihdrDataOffset + 4, 4));
        var bitDepth = png[ihdrDataOffset + 8];
        var colorType = png[ihdrDataOffset + 9];
        var interlace = png[ihdrDataOffset + 12];

        if (width <= 0 || height <= 0)
        {
            throw Invalid(label, "the image has no pixels");
        }

        var validDepth = colorType switch
        {
            Grayscale => bitDepth is 1 or 2 or 4 or 8 or 16,
            Indexed => bitDepth is 1 or 2 or 4 or 8,
            Truecolor or GrayscaleAlpha or TruecolorAlpha => bitDepth is 8 or 16,
            _ => false
        };
        if (!validDepth || png[ihdrDataOffset + 10] != 0 || png[ihdrDataOffset + 11] != 0 || interlace > 1)
        {
            throw Invalid(label, "the IHDR chunk has an unsupported combination of colour type, bit depth, compression, filter or interlace method");
        }

        return new PngHeader(width, height, bitDepth, colorType, interlace);
    }

    private static PdfImage CreateCore(byte[] png, string label)
    {
        var header = ReadHeader(png, label);
        var (width, height, bitDepth, colorType, interlace) = header;
        if ((long)width * height > ImageInfo.MaxPixels)
        {
            throw new InvalidOperationException(ImageInfo.TooLargeMessage(label, width, height));
        }

        var chunks = ReadChunks(png, label);
        var channels = header.Channels;

        byte[]? palette = null;
        if (colorType == Indexed)
        {
            palette = chunks.Palette;
            if (palette is null || palette.Length == 0 || palette.Length % 3 != 0 || palette.Length / 3 > (1 << bitDepth))
            {
                throw Invalid(label, "the PLTE chunk is missing or has an invalid length");
            }
        }

        var passes = interlace == 1 ? Adam7 : SinglePass;
        var bitsPerPixel = channels * bitDepth;
        var expectedLength = ScanlineBytes(width, height, bitsPerPixel, passes);
        var hash = PdfImage.HashOf(png);
        var colorSpace = ColorSpace(colorType, palette);

        if (IsPassThrough(bitDepth, colorType, interlace, chunks.Transparency is not null))
        {
            CheckScanlines(chunks.ImageData, width, height, channels, palette is null ? 256 : palette.Length / 3, expectedLength, label);

            var parameters = new PdfDictionary
            {
                ["Predictor"] = 15,
                ["Colors"] = channels,
                ["BitsPerComponent"] = 8,
                ["Columns"] = width,
            };
            return new PdfImage(hash, width, height, colorSpace, chunks.ImageData, PdfName.Of("FlateDecode"), parameters);
        }

        var data = Inflate(chunks.ImageData, expectedLength);
        if (data.Length < expectedLength)
        {
            throw Invalid(label, "the image data is shorter than its size requires");
        }

        var decoder = new Decoder(width, height, bitDepth, colorType, palette, chunks.Transparency, label);
        decoder.Decode(data, passes);
        return new PdfImage(hash, width, height, colorSpace, decoder.Color, softMask: decoder.SoftMask);
    }

    private static PdfObject ColorSpace(byte colorType, byte[]? palette)
    {
        return colorType switch
        {
            Grayscale or GrayscaleAlpha => PdfName.Of("DeviceGray"),
            Truecolor or TruecolorAlpha => PdfName.Of("DeviceRGB"),
            _ => PdfArray.Of(PdfName.Of("Indexed"), PdfName.Of("DeviceRGB"), (palette!.Length / 3) - 1, new PdfHexString(palette))
        };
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

    // The filtered scanline bytes the image needs: per pass, one filter byte plus the packed samples of each row.
    private static long ScanlineBytes(int width, int height, int bitsPerPixel, (int X, int Y, int Dx, int Dy)[] passes)
    {
        var total = 0L;
        foreach (var (startX, startY, stepX, stepY) in passes)
        {
            var passWidth = (width - startX + stepX - 1) / stepX;
            var passHeight = (height - startY + stepY - 1) / stepY;
            if (passWidth > 0 && passHeight > 0)
            {
                total += passHeight * (1 + ((((long)passWidth * bitsPerPixel) + 7) / 8));
            }
        }

        return total;
    }

    // Checks the rows of a pass-through image (8 bits, not interlaced) as they are inflated, keeping at most two rows:
    // every row is there, its filter type is defined and, with fewer than 256 palette entries, every index is in the
    // palette. Only the indices need the rows unfiltered; otherwise the row bytes are read and dropped. The rows are
    // allocated only after a first pass has counted that the data holds them, so a small file claiming a wide image
    // costs no more than its data.
    private static void CheckScanlines(
        byte[] compressed, int width, int height, int channels, int paletteEntries, long expectedLength, string label)
    {
        var stride = (long)width * channels;
        var checkIndices = paletteEntries < 256;
        if (checkIndices && InflatedLength(compressed, expectedLength) < expectedLength)
        {
            throw Invalid(label, "the image data is shorter than its size requires");
        }

        using var input = new MemoryStream(compressed);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        var current = checkIndices ? new byte[stride] : new byte[Math.Min(stride, 81920)];
        var previous = checkIndices ? new byte[stride] : [];
        Span<byte> filter = stackalloc byte[1];

        for (var row = 0; row < height; row++)
        {
            ReadExactly(zlib, filter, label);
            if (filter[0] > 4)
            {
                throw UndefinedFilter(label, filter[0]);
            }

            if (!checkIndices)
            {
                for (var remaining = stride; remaining > 0; remaining -= current.Length)
                {
                    ReadExactly(zlib, current.AsSpan(0, (int)Math.Min(remaining, current.Length)), label);
                }

                continue;
            }

            ReadExactly(zlib, current, label);
            Unfilter(filter[0], current, previous, unit: 1, label);
            foreach (var index in current)
            {
                if (index >= paletteEntries)
                {
                    throw PaletteIndexOutOfRange(label, index, paletteEntries);
                }
            }

            (previous, current) = (current, previous);
        }
    }

    // Counts at most expectedLength inflated bytes without keeping them.
    private static long InflatedLength(byte[] compressed, long expectedLength)
    {
        using var input = new MemoryStream(compressed);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        var buffer = new byte[81920];
        var total = 0L;
        while (total < expectedLength)
        {
            var read = zlib.Read(buffer, 0, (int)Math.Min(buffer.Length, expectedLength - total));
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static void ReadExactly(Stream stream, Span<byte> buffer, string label)
    {
        if (stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) < buffer.Length)
        {
            throw Invalid(label, "the image data is shorter than its size requires");
        }
    }

    // Reverses the PNG scanline filter; `unit` is the bytes per complete pixel (at least one).
    private static void Unfilter(byte filter, Span<byte> current, ReadOnlySpan<byte> previous, int unit, string label)
    {
        switch (filter)
        {
            case 0:
                break;
            case 1:
                for (var i = unit; i < current.Length; i++)
                {
                    current[i] += current[i - unit];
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
                    var left = i >= unit ? current[i - unit] : 0;
                    current[i] += (byte)((left + previous[i]) / 2);
                }

                break;
            case 4:
                for (var i = 0; i < current.Length; i++)
                {
                    var left = i >= unit ? current[i - unit] : 0;
                    var upLeft = i >= unit ? previous[i - unit] : 0;
                    current[i] += (byte)Paeth(left, previous[i], upLeft);
                }

                break;
            default:
                throw UndefinedFilter(label, filter);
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

    private static InvalidOperationException UndefinedFilter(string label, byte filter)
    {
        return Invalid(label, $"scanline filter type {filter} is not defined");
    }

    private static InvalidOperationException PaletteIndexOutOfRange(string label, int index, int entries)
    {
        return Invalid(label, $"palette index {index} is out of range (the palette has {entries} entries)");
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

    private static InvalidOperationException Invalid(string label, string reason, Exception? inner = null)
    {
        return new InvalidOperationException($"{label} is not a valid PNG image: {reason}.", inner);
    }

    private sealed record PngChunks(byte[]? Palette, byte[]? Transparency, byte[] ImageData);

    /// <summary>The IHDR fields: pixel size, bit depth, colour type (0, 2, 3, 4 or 6) and interlace method.</summary>
    internal readonly record struct PngHeader(int Width, int Height, byte BitDepth, byte ColorType, byte Interlace)
    {
        /// <summary>Samples per pixel: 1 for gray and palette, 2 for gray and alpha, 3 for RGB, 4 for RGB and alpha.</summary>
        public int Channels => ColorType switch
        {
            Truecolor => 3,
            GrayscaleAlpha => 2,
            TruecolorAlpha => 4,
            _ => 1
        };
    }

    /// <summary>Decodes scanlines to 8-bit colour samples (gray, RGB or palette index) and an alpha plane.</summary>
    private sealed class Decoder
    {
        private readonly int _width;
        private readonly int _height;
        private readonly int _bitDepth;
        private readonly byte _colorType;
        private readonly int _channels;
        private readonly int _colorChannels;
        private readonly int _paletteEntries;
        private readonly byte[]? _paletteAlpha;
        private readonly int[]? _transparentKey;
        private readonly string _label;
        private readonly byte[]? _alpha;
        private bool _anyTransparent;

        public Decoder(int width, int height, int bitDepth, byte colorType, byte[]? palette, byte[]? transparency, string label)
        {
            _width = width;
            _height = height;
            _bitDepth = bitDepth;
            _colorType = colorType;
            _label = label;
            _channels = colorType switch
            {
                Truecolor => 3,
                GrayscaleAlpha => 2,
                TruecolorAlpha => 4,
                _ => 1
            };
            _colorChannels = colorType is Truecolor or TruecolorAlpha ? 3 : 1;
            _paletteEntries = palette is null ? 0 : palette.Length / 3;

            var hasAlpha = colorType is GrayscaleAlpha or TruecolorAlpha;
            if (transparency is not null)
            {
                switch (colorType)
                {
                    case Indexed:
                        _paletteAlpha = transparency.Length > 0 ? transparency[..Math.Min(transparency.Length, _paletteEntries)] : null;
                        hasAlpha = _paletteAlpha is not null;
                        break;
                    case Grayscale:
                        _transparentKey = ReadKey(transparency, 1);
                        hasAlpha = true;
                        break;
                    case Truecolor:
                        _transparentKey = ReadKey(transparency, 3);
                        hasAlpha = true;
                        break;
                }
            }

            Color = new byte[width * height * _colorChannels];
            _alpha = hasAlpha ? new byte[width * height] : null;
        }

        public byte[] Color { get; }

        /// <summary>The alpha plane, or null when every pixel is fully opaque.</summary>
        public byte[]? SoftMask => _anyTransparent ? _alpha : null;

        public void Decode(byte[] data, (int X, int Y, int Dx, int Dy)[] passes)
        {
            var bitsPerPixel = _channels * _bitDepth;
            var unit = Math.Max(1, bitsPerPixel / 8);
            var position = 0;
            Span<int> samples = stackalloc int[4];

            foreach (var (startX, startY, stepX, stepY) in passes)
            {
                var passWidth = (_width - startX + stepX - 1) / stepX;
                var passHeight = (_height - startY + stepY - 1) / stepY;
                if (passWidth <= 0 || passHeight <= 0)
                {
                    continue;
                }

                var stride = (int)((((long)passWidth * bitsPerPixel) + 7) / 8);
                var previous = new byte[stride];
                var current = new byte[stride];

                for (var row = 0; row < passHeight; row++)
                {
                    if (position + 1 + stride > data.Length)
                    {
                        throw Invalid(_label, "the image data is shorter than its size requires");
                    }

                    var filter = data[position];
                    data.AsSpan(position + 1, stride).CopyTo(current);
                    position += 1 + stride;
                    Unfilter(filter, current, previous, unit, _label);

                    var y = startY + (row * stepY);
                    for (var column = 0; column < passWidth; column++)
                    {
                        for (var channel = 0; channel < _channels; channel++)
                        {
                            samples[channel] = Sample(current, (column * _channels) + channel);
                        }

                        Store((y * _width) + startX + (column * stepX), samples);
                    }

                    (previous, current) = (current, previous);
                }
            }
        }

        private static int[]? ReadKey(byte[] transparency, int count)
        {
            if (transparency.Length < count * 2)
            {
                return null;
            }

            var key = new int[count];
            for (var i = 0; i < count; i++)
            {
                key[i] = BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(i * 2, 2));
            }

            return key;
        }

        // The raw value of sample number `index` in a row (1, 2, 4, 8 or 16 bits).
        private int Sample(byte[] row, int index)
        {
            switch (_bitDepth)
            {
                case 8:
                    return row[index];
                case 16:
                    return (row[index * 2] << 8) | row[(index * 2) + 1];
                default:
                    var bit = index * _bitDepth;
                    return (row[bit >> 3] >> (8 - _bitDepth - (bit & 7))) & ((1 << _bitDepth) - 1);
            }
        }

        private byte ToEightBits(int sample)
        {
            return _bitDepth switch
            {
                8 => (byte)sample,
                16 => (byte)(sample >> 8),
                _ => (byte)(sample * 255 / ((1 << _bitDepth) - 1))
            };
        }

        private void Store(int pixel, ReadOnlySpan<int> samples)
        {
            byte alpha = 255;
            switch (_colorType)
            {
                case Indexed:
                    var index = samples[0];
                    if (index >= _paletteEntries)
                    {
                        throw PaletteIndexOutOfRange(_label, index, _paletteEntries);
                    }

                    Color[pixel] = (byte)index;
                    if (_paletteAlpha is not null && index < _paletteAlpha.Length)
                    {
                        alpha = _paletteAlpha[index];
                    }

                    break;
                case Grayscale:
                    Color[pixel] = ToEightBits(samples[0]);
                    if (_transparentKey is not null && samples[0] == _transparentKey[0])
                    {
                        alpha = 0;
                    }

                    break;
                case GrayscaleAlpha:
                    Color[pixel] = ToEightBits(samples[0]);
                    alpha = ToEightBits(samples[1]);
                    break;
                case Truecolor:
                    Color[pixel * 3] = ToEightBits(samples[0]);
                    Color[(pixel * 3) + 1] = ToEightBits(samples[1]);
                    Color[(pixel * 3) + 2] = ToEightBits(samples[2]);
                    if (_transparentKey is not null && samples[0] == _transparentKey[0] &&
                        samples[1] == _transparentKey[1] && samples[2] == _transparentKey[2])
                    {
                        alpha = 0;
                    }

                    break;
                default:
                    Color[pixel * 3] = ToEightBits(samples[0]);
                    Color[(pixel * 3) + 1] = ToEightBits(samples[1]);
                    Color[(pixel * 3) + 2] = ToEightBits(samples[2]);
                    alpha = ToEightBits(samples[3]);
                    break;
            }

            if (_alpha is not null)
            {
                _alpha[pixel] = alpha;
                _anyTransparent |= alpha != 255;
            }
        }
    }
}
