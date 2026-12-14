using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Pdf;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Tokens;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// PNG and JPEG images as PDF image XObjects (<see cref="PngImage"/>, <see cref="JpegImage"/>), written with
/// <see cref="PdfWriter"/> and read back with PdfPig: colour space, filter, samples and soft mask.
/// </summary>
public sealed class PdfImageTests
{
    private const int Width = 17;
    private const int Height = 11;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Png_EightBitGray_KeepsItsCompressedDataWithAPredictor(byte filter)
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 0, (x, y) => Sample(x, y, 255), filter: filter);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal("FlateDecode", Name(image.ImageDictionary, "Filter"));
            var parameters = (DictionaryToken)image.ImageDictionary.Data["DecodeParms"];
            Assert.Equal(15, ((NumericToken)parameters.Data["Predictor"]).Int);
            Assert.Equal(1, ((NumericToken)parameters.Data["Colors"]).Int);
            Assert.Equal(Width, ((NumericToken)parameters.Data["Columns"]).Int);
            Assert.Equal("DeviceGray", Name(image.ImageDictionary, "ColorSpace"));
            Assert.False(image.ImageDictionary.Data.ContainsKey("SMask"));
            Assert.Equal(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 255)), Samples(image));
        }
    }

    [Fact]
    public void Png_EightBitRgb_IsPassedThroughAsDeviceRgb()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 2, (x, y) => 0, filter: 4, channelSample: Rgb);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal("FlateDecode", Name(image.ImageDictionary, "Filter"));
            Assert.Equal(3, ((NumericToken)((DictionaryToken)image.ImageDictionary.Data["DecodeParms"]).Data["Colors"]).Int);
            Assert.Equal("DeviceRGB", Name(image.ImageDictionary, "ColorSpace"));
            Assert.Equal(Expected(Width, Height, 3, Rgb), Samples(image));
        }
    }

    [Fact]
    public void Png_EightBitPalette_IsPassedThroughAsIndexed()
    {
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.Build(Width, Height, 8, colorType: 3, (x, y) => Sample(x, y, 2), palette);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal("FlateDecode", Name(image.ImageDictionary, "Filter"));
            var colorSpace = (ArrayToken)image.ImageDictionary.Data["ColorSpace"];
            Assert.Equal("Indexed", ((NameToken)colorSpace.Data[0]).Data);
            Assert.Equal("DeviceRGB", ((NameToken)colorSpace.Data[1]).Data);
            Assert.Equal(2, ((NumericToken)colorSpace.Data[2]).Int);
            Assert.Equal(palette, ((HexToken)colorSpace.Data[3]).Bytes.ToArray());
            Assert.Equal(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 2)), Samples(image));
        }
    }

    [Fact]
    public void Png_RgbWithAlpha_IsDecodedWithASoftMask()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 6, (x, y) => 0, channelSample: Rgba);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.False(image.ImageDictionary.Data.ContainsKey("DecodeParms"));
            Assert.Equal("DeviceRGB", Name(image.ImageDictionary, "ColorSpace"));
            Assert.Equal(Expected(Width, Height, 3, Rgba), Samples(image));
            var mask = Assert.IsAssignableFrom<IPdfImage>(image.MaskImage);
            Assert.Equal(Width, mask.WidthInSamples);
            Assert.Equal("DeviceGray", Name(mask.ImageDictionary, "ColorSpace"));
            Assert.Equal(Expected(Width, Height, 1, (x, y, _) => Rgba(x, y, 3)), Samples(mask));
        }
    }

    [Fact]
    public void Png_GrayWithAlphaFullyOpaque_HasNoSoftMask()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 4, (x, y) => 0, channelSample: (x, y, c) => c == 0 ? x * 10 : 255);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal("DeviceGray", Name(image.ImageDictionary, "ColorSpace"));
            Assert.False(image.ImageDictionary.Data.ContainsKey("SMask"));
            Assert.Equal(Expected(Width, Height, 1, (x, y, _) => x * 10), Samples(image));
        }
    }

    [Fact]
    public void Png_SixteenBitRgb_KeepsTheHighByteAndMatchesItsTransparentColourOnSixteenBits()
    {
        // Pixel (0, 0) is the transparent colour; (1, 0) has the same high bytes but different low bytes.
        static int Sample16(int x, int y, int c) => (x, y) == (0, 0) ? 0x1234 : (x, y) == (1, 0) ? 0x1235 : (x * 1000) + (c * 300) + y;
        var png = TestPng.Build(Width, Height, 16, colorType: 2, (x, y) => 0, transparency: [0x12, 0x34, 0x12, 0x34, 0x12, 0x34], channelSample: Sample16);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal(Expected(Width, Height, 3, (x, y, c) => Sample16(x, y, c) >> 8), Samples(image));
            var mask = Samples(Assert.IsAssignableFrom<IPdfImage>(image.MaskImage));
            Assert.Equal(0, mask[0]);
            Assert.Equal(255, mask[1]);
            Assert.Equal(Width * Height - 1, mask.Count(alpha => alpha == 255));
        }
    }

    [Fact]
    public void Png_InterlacedRgb_IsDecoded()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 2, (x, y) => 0, interlaced: true, filter: 1, channelSample: Rgb);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.False(image.ImageDictionary.Data.ContainsKey("DecodeParms"));
            Assert.Equal(Expected(Width, Height, 3, Rgb), Samples(image));
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(4, false)]
    public void Png_LowBitDepthGray_IsScaledToEightBits(int bitDepth, bool interlaced)
    {
        var maximum = (1 << bitDepth) - 1;
        var png = TestPng.Build(Width, Height, bitDepth, colorType: 0, (x, y) => Sample(x, y, maximum), interlaced: interlaced);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal("DeviceGray", Name(image.ImageDictionary, "ColorSpace"));
            Assert.Equal(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, maximum) * 255 / maximum), Samples(image));
        }
    }

    [Fact]
    public void Png_PaletteWithTransparency_KeepsTheIndicesAndWritesASoftMask()
    {
        var palette = new byte[] { 0, 0, 0, 255, 255, 255, 255, 0, 0, 0, 0, 255 };
        var png = TestPng.Build(Width, Height, 2, colorType: 3, (x, y) => Sample(x, y, 3), palette, transparency: [0, 128]);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal("Indexed", ((NameToken)((ArrayToken)image.ImageDictionary.Data["ColorSpace"]).Data[0]).Data);
            Assert.Equal(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 3)), Samples(image));
            var alpha = new[] { 0, 128, 255, 255 };
            Assert.Equal(
                Expected(Width, Height, 1, (x, y, _) => alpha[Sample(x, y, 3)]),
                Samples(Assert.IsAssignableFrom<IPdfImage>(image.MaskImage)));
        }
    }

    [Fact]
    public void Png_DataShorterThanItsSize_ThrowsNamingTheImage()
    {
        var png = TestPng.BuildFromScanlines(Width, Height, 8, colorType: 2, new byte[10]);

        var exception = Assert.Throws<InvalidOperationException>(() => PngImage.Create(png, "image 'short.png'"));

        Assert.Equal("image 'short.png' is not a valid PNG image: the image data is shorter than its size requires.", exception.Message);
    }

    [Fact]
    public void Png_UndefinedScanlineFilter_ThrowsNamingTheImage()
    {
        var png = TestPng.Build(Width, Height, 1, colorType: 0, (x, y) => 0, filter: 7);

        var exception = Assert.Throws<InvalidOperationException>(() => PngImage.Create(png, "image 'qr.png'"));

        Assert.Equal("image 'qr.png' is not a valid PNG image: scanline filter type 7 is not defined.", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void Png_PassThroughWithAnUndefinedScanlineFilter_ThrowsNamingTheImage(byte colorType)
    {
        var palette = new byte[256 * 3];
        var png = TestPng.Build(Width, Height, 8, colorType, (x, y) => x, palette: colorType == 3 ? palette : null, filter: 5);

        var exception = Assert.Throws<InvalidOperationException>(() => PngImage.Create(png, "image 'photo.png'"));

        Assert.Equal("image 'photo.png' is not a valid PNG image: scanline filter type 5 is not defined.", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Png_PassThroughPaletteIndexBeyondThePalette_ThrowsNamingTheImage(byte filter)
    {
        // Three palette entries; the last pixel of the image uses index 3.
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.Build(
            Width, Height, 8, colorType: 3, (x, y) => x == Width - 1 && y == Height - 1 ? 3 : Sample(x, y, 2), palette, filter: filter);

        var exception = Assert.Throws<InvalidOperationException>(() => PngImage.Create(png, "image 'logo.png'"));

        Assert.Equal(
            "image 'logo.png' is not a valid PNG image: palette index 3 is out of range (the palette has 3 entries).",
            exception.Message);
    }

    [Fact]
    public void Png_PassThroughPaletteWithFilteredRows_KeepsTheOriginalImageData()
    {
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.Build(Width, Height, 8, colorType: 3, (x, y) => Sample(x, y, 2), palette, filter: 4);

        var image = ReadBack(PngImage.Create(png, "image"), out var document);

        using (document)
        {
            Assert.Equal("FlateDecode", Name(image.ImageDictionary, "Filter"));
            Assert.Equal(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 2)), Samples(image));
        }
    }

    [Fact]
    public void Png_HeaderLargerThanItsImageData_ThrowsWithoutAllocatingThePixels()
    {
        // 7000 x 7000 is under the limit, but the data holds two scanlines: the pixel buffers must not be allocated.
        var png = TestPng.BuildFromScanlines(7000, 7000, 1, colorType: 0, new byte[2 * (1 + 875)]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.Throws<InvalidOperationException>(() => PngImage.Create(png, "image 'short.png'"));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal("image 'short.png' is not a valid PNG image: the image data is shorter than its size requires.", exception.Message);
        Assert.True(allocated < 10_000_000, $"Rejecting the image allocated {allocated} bytes.");
    }

    [Fact]
    public void Png_PassThroughPaletteHeaderLargerThanItsImageData_ThrowsWithoutAllocatingTheRows()
    {
        // 40,000,000 x 1 is under the limit, but the data holds two bytes: the row buffers must not be allocated.
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.BuildFromScanlines(40_000_000, 1, 8, colorType: 3, new byte[2], palette);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.Throws<InvalidOperationException>(() => PngImage.Create(png, "image 'short.png'"));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal("image 'short.png' is not a valid PNG image: the image data is shorter than its size requires.", exception.Message);
        Assert.True(allocated < 10_000_000, $"Rejecting the image allocated {allocated} bytes.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void Png_ImageDataThatInflatesFarBeyondTheImage_ReadsOnlyTheImage(int bitDepth)
    {
        // A 17 x 11 image whose IDAT inflates to 64 MB: only the 11 scanlines are inflated (or counted).
        var png = TestPng.BuildFromScanlines(Width, Height, bitDepth, colorType: 0, new byte[64 * 1024 * 1024]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var image = PngImage.Create(png, "image 'bomb.png'");
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(Width, image.Width);
        Assert.True(allocated < 10_000_000, $"Preparing the image allocated {allocated} bytes.");
    }

    [Theory]
    [InlineData(1, "DeviceGray")]
    [InlineData(3, "DeviceRGB")]
    [InlineData(4, "DeviceCMYK")]
    public void Jpeg_ColourSpaceFollowsTheComponentCount(int components, string colorSpace)
    {
        var jpeg = TestJpeg.Build(components, adobe: false);

        var image = ReadBack(JpegImage.Create(jpeg, "image"), out var document);

        using (document)
        {
            Assert.Equal("DCTDecode", Name(image.ImageDictionary, "Filter"));
            Assert.Equal(colorSpace, Name(image.ImageDictionary, "ColorSpace"));
            Assert.Equal(200, image.WidthInSamples);
            Assert.Equal(100, image.HeightInSamples);
            Assert.False(image.ImageDictionary.Data.ContainsKey("Decode"));
            Assert.Equal(jpeg, image.RawBytes.ToArray());
        }
    }

    [Fact]
    public void Jpeg_AdobeCmyk_IsInvertedWithADecodeArray()
    {
        var image = ReadBack(JpegImage.Create(TestJpeg.Build(4, adobe: true), "image"), out var document);

        using (document)
        {
            Assert.Equal([1d, 0, 1, 0, 1, 0, 1, 0], image.Decode);
        }
    }

    [Fact]
    public void Jpeg_AdobeRgb_HasNoDecodeArray()
    {
        var image = ReadBack(JpegImage.Create(TestJpeg.Build(3, adobe: true), "image"), out var document);

        using (document)
        {
            Assert.False(image.ImageDictionary.Data.ContainsKey("Decode"));
        }
    }

    [Theory]
    [InlineData(2, 8, "has 2 colour components")]
    [InlineData(3, 12, "has 12 bits per sample")]
    public void Jpeg_Unsupported_ThrowsNamingTheImage(int components, int precision, string expected)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => JpegImage.Create(TestJpeg.Build(components, adobe: false, precision), "image 'photo.jpg'"));

        Assert.StartsWith("image 'photo.jpg' ", exception.Message, StringComparison.Ordinal);
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0xC1)]
    [InlineData(0xC2)]
    public void Jpeg_ExtendedAndProgressiveHuffmanFrames_AreEmbedded(int frameMarker)
    {
        var image = JpegImage.Create(TestJpeg.Build(3, adobe: false, frameMarker: (byte)frameMarker), "image");

        Assert.Equal(200, image.Width);
    }

    [Theory]
    [InlineData(0xC3, "SOF3, lossless")]
    [InlineData(0xC5, "SOF5, hierarchical")]
    [InlineData(0xC6, "SOF6, hierarchical")]
    [InlineData(0xC7, "SOF7, hierarchical")]
    [InlineData(0xC9, "SOF9, arithmetic-coded")]
    [InlineData(0xCA, "SOF10, arithmetic-coded")]
    [InlineData(0xCB, "SOF11, arithmetic-coded")]
    [InlineData(0xCD, "SOF13, hierarchical")]
    [InlineData(0xCE, "SOF14, hierarchical")]
    [InlineData(0xCF, "SOF15, hierarchical")]
    public void Jpeg_UnsupportedCodingProcess_ThrowsNamingTheImage(int frameMarker, string expected)
    {
        var jpeg = TestJpeg.Build(3, adobe: false, frameMarker: (byte)frameMarker);

        var exception = Assert.Throws<InvalidOperationException>(() => JpegImage.Create(jpeg, "image 'photo.jpg'"));
        var validation = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read(jpeg, "image 'photo.jpg'"));

        Assert.StartsWith("image 'photo.jpg' uses an unsupported JPEG coding process (" + expected + ")", exception.Message, StringComparison.Ordinal);
        Assert.Contains("only baseline, extended and progressive Huffman-coded JPEG images are supported", exception.Message, StringComparison.Ordinal);
        Assert.Equal(exception.Message, validation.Message);
    }

    [Fact]
    public void Jpeg_HierarchicalWithABaselineFrame_ThrowsNamingTheImage()
    {
        var jpeg = TestJpeg.Build(3, adobe: false, hierarchical: true);

        var exception = Assert.Throws<InvalidOperationException>(() => JpegImage.Create(jpeg, "image 'photo.jpg'"));

        Assert.StartsWith("image 'photo.jpg' uses an unsupported JPEG coding process (hierarchical)", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SameBytes_HaveTheSameContentHash()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 0, (x, y) => x);

        Assert.Equal(PngImage.Create(png, "a").ContentHash, PngImage.Create([.. png], "b").ContentHash);
        Assert.NotEqual(PngImage.Create(png, "a").ContentHash, JpegImage.Create(TestJpeg.Build(3, false), "c").ContentHash);
    }

    private static int Sample(int x, int y, int maximum) => ((x * 7) + (y * 3)) % (maximum + 1);

    private static int Rgb(int x, int y, int channel) => ((x * 13) + (y * 29) + (channel * 71)) % 256;

    private static int Rgba(int x, int y, int channel) => channel == 3 ? (x * 15) % 256 : Rgb(x, y, channel);

    private static byte[] Expected(int width, int height, int channels, Func<int, int, int, int> sample)
    {
        var bytes = new byte[width * height * channels];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < channels; c++)
                {
                    bytes[(((y * width) + x) * channels) + c] = (byte)sample(x, y, c);
                }
            }
        }

        return bytes;
    }

    private static string Name(DictionaryToken dictionary, string key) => ((NameToken)dictionary.Data[key]).Data;

    private static byte[] Samples(IPdfImage image)
    {
        Assert.True(image.TryGetBytesAsMemory(out var bytes));
        return bytes.ToArray();
    }

    /// <summary>Writes the image on a page with <see cref="MinimalPdf"/> and reads it back with PdfPig.</summary>
    private static IPdfImage ReadBack(PdfImage pdfImage, out PdfDocument document)
    {
        var pdf = MinimalPdf.Write((writer, resources) =>
        {
            resources["XObject"] = new PdfDictionary { ["Im1"] = pdfImage.Write(writer) };
            return new PdfContentBuilder().DrawImage("Im1", 72, 600, 100, 50);
        });

        document = PdfDocument.Open(pdf);
        var image = Assert.Single(document.GetPage(1).GetImages());
        Assert.Equal(pdfImage.Width, image.WidthInSamples);
        Assert.Equal(pdfImage.Height, image.HeightInSamples);
        Assert.Equal(8, image.BitsPerComponent);
        return image;
    }
}

/// <summary>JPEG headers for tests: SOI, an optional APP14 "Adobe" segment, a SOF0 frame header, SOS and EOI.</summary>
internal static class TestJpeg
{
    public static byte[] Build(int components, bool adobe, int precision = 8, byte frameMarker = 0xC0, bool hierarchical = false)
    {
        var bytes = new List<byte> { 0xFF, 0xD8 };
        if (adobe)
        {
            // APP14: "Adobe", version 100, flags 0, flags 0, transform 0 (CMYK) or 1 (YCbCr).
            bytes.AddRange([0xFF, 0xEE, 0x00, 0x0E, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0x00, 0x64, 0, 0, 0, 0, (byte)(components == 3 ? 1 : 0)]);
        }

        if (hierarchical)
        {
            // DHP: the hierarchical progression's own frame header (precision 8, 100 x 200, the component count).
            bytes.AddRange([0xFF, 0xDE, 0x00, 0x08, 0x08, 0x00, 0x64, 0x00, 0xC8, (byte)components]);
        }

        var frameLength = 8 + (3 * components);
        bytes.AddRange([0xFF, frameMarker, 0x00, (byte)frameLength, (byte)precision, 0x00, 0x64, 0x00, 0xC8, (byte)components]);
        for (var component = 1; component <= components; component++)
        {
            bytes.AddRange([(byte)component, 0x11, 0x00]);
        }

        bytes.AddRange([0xFF, 0xDA, 0x00, 0x02, 0xFF, 0xD9]);
        return [.. bytes];
    }
}
