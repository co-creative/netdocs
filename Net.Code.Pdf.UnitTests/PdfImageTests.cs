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

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(4)]
    public async Task Png_EightBitGray_KeepsItsCompressedDataWithAPredictor(byte filter)
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 0, (x, y) => Sample(x, y, 255), filter: filter);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(Name(image.ImageDictionary, "Filter")).IsEqualTo("FlateDecode");
            var parameters = (DictionaryToken)image.ImageDictionary.Data["DecodeParms"];
            await Assert.That(((NumericToken)parameters.Data["Predictor"]).Int).IsEqualTo(15);
            await Assert.That(((NumericToken)parameters.Data["Colors"]).Int).IsEqualTo(1);
            await Assert.That(((NumericToken)parameters.Data["Columns"]).Int).IsEqualTo(Width);
            await Assert.That(Name(image.ImageDictionary, "ColorSpace")).IsEqualTo("DeviceGray");
            await Assert.That(image.ImageDictionary.Data.ContainsKey("SMask")).IsFalse();
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 255)), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_EightBitRgb_IsPassedThroughAsDeviceRgb()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 2, (x, y) => 0, filter: 4, channelSample: Rgb);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(Name(image.ImageDictionary, "Filter")).IsEqualTo("FlateDecode");
            await Assert.That(((NumericToken)((DictionaryToken)image.ImageDictionary.Data["DecodeParms"]).Data["Colors"]).Int).IsEqualTo(3);
            await Assert.That(Name(image.ImageDictionary, "ColorSpace")).IsEqualTo("DeviceRGB");
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 3, Rgb), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_EightBitPalette_IsPassedThroughAsIndexed()
    {
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.Build(Width, Height, 8, colorType: 3, (x, y) => Sample(x, y, 2), palette);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(Name(image.ImageDictionary, "Filter")).IsEqualTo("FlateDecode");
            var colorSpace = (ArrayToken)image.ImageDictionary.Data["ColorSpace"];
            await Assert.That(((NameToken)colorSpace.Data[0]).Data).IsEqualTo("Indexed");
            await Assert.That(((NameToken)colorSpace.Data[1]).Data).IsEqualTo("DeviceRGB");
            await Assert.That(((NumericToken)colorSpace.Data[2]).Int).IsEqualTo(2);
            await Assert.That(((HexToken)colorSpace.Data[3]).Bytes.ToArray()).IsEquivalentTo(palette, CollectionOrdering.Matching);
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 2)), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_RgbWithAlpha_IsDecodedWithASoftMask()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 6, (x, y) => 0, channelSample: Rgba);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(image.ImageDictionary.Data.ContainsKey("DecodeParms")).IsFalse();
            await Assert.That(Name(image.ImageDictionary, "ColorSpace")).IsEqualTo("DeviceRGB");
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 3, Rgba), CollectionOrdering.Matching);
            var mask = (await Assert.That(image.MaskImage).IsAssignableTo<IPdfImage>())!;
            await Assert.That(mask.WidthInSamples).IsEqualTo(Width);
            await Assert.That(Name(mask.ImageDictionary, "ColorSpace")).IsEqualTo("DeviceGray");
            await Assert.That(await Samples(mask)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => Rgba(x, y, 3)), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_GrayWithAlphaFullyOpaque_HasNoSoftMask()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 4, (x, y) => 0, channelSample: (x, y, c) => c == 0 ? x * 10 : 255);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(Name(image.ImageDictionary, "ColorSpace")).IsEqualTo("DeviceGray");
            await Assert.That(image.ImageDictionary.Data.ContainsKey("SMask")).IsFalse();
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => x * 10), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_SixteenBitRgb_KeepsTheHighByteAndMatchesItsTransparentColourOnSixteenBits()
    {
        // Pixel (0, 0) is the transparent colour; (1, 0) has the same high bytes but different low bytes.
        static int Sample16(int x, int y, int c) => (x, y) == (0, 0) ? 0x1234 : (x, y) == (1, 0) ? 0x1235 : (x * 1000) + (c * 300) + y;
        var png = TestPng.Build(Width, Height, 16, colorType: 2, (x, y) => 0, transparency: [0x12, 0x34, 0x12, 0x34, 0x12, 0x34], channelSample: Sample16);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 3, (x, y, c) => Sample16(x, y, c) >> 8), CollectionOrdering.Matching);
            var mask = await Samples((await Assert.That(image.MaskImage).IsAssignableTo<IPdfImage>())!);
            await Assert.That(mask[0]).IsEqualTo(0);
            await Assert.That(mask[1]).IsEqualTo(255);
            await Assert.That(mask.Count(alpha => alpha == 255)).IsEqualTo(Width * Height - 1);
        }
    }

    [Test]
    public async Task Png_InterlacedRgb_IsDecoded()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 2, (x, y) => 0, interlaced: true, filter: 1, channelSample: Rgb);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(image.ImageDictionary.Data.ContainsKey("DecodeParms")).IsFalse();
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 3, Rgb), CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments(1, false)]
    [Arguments(2, true)]
    [Arguments(4, false)]
    public async Task Png_LowBitDepthGray_IsScaledToEightBits(int bitDepth, bool interlaced)
    {
        var maximum = (1 << bitDepth) - 1;
        var png = TestPng.Build(Width, Height, bitDepth, colorType: 0, (x, y) => Sample(x, y, maximum), interlaced: interlaced);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(Name(image.ImageDictionary, "ColorSpace")).IsEqualTo("DeviceGray");
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, maximum) * 255 / maximum), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_PaletteWithTransparency_KeepsTheIndicesAndWritesASoftMask()
    {
        var palette = new byte[] { 0, 0, 0, 255, 255, 255, 255, 0, 0, 0, 0, 255 };
        var png = TestPng.Build(Width, Height, 2, colorType: 3, (x, y) => Sample(x, y, 3), palette, transparency: [0, 128]);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(((NameToken)((ArrayToken)image.ImageDictionary.Data["ColorSpace"]).Data[0]).Data).IsEqualTo("Indexed");
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 3)), CollectionOrdering.Matching);
            var alpha = new[] { 0, 128, 255, 255 };
            await Assert.That(await Samples((await Assert.That(image.MaskImage).IsAssignableTo<IPdfImage>())!)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => alpha[Sample(x, y, 3)]), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_DataShorterThanItsSize_ThrowsNamingTheImage()
    {
        var png = TestPng.BuildFromScanlines(Width, Height, 8, colorType: 2, new byte[10]);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => PngImage.Create(png, "image 'short.png'"));

        await Assert.That(exception.Message).IsEqualTo("image 'short.png' is not a valid PNG image: the image data is shorter than its size requires.");
    }

    [Test]
    public async Task Png_UndefinedScanlineFilter_ThrowsNamingTheImage()
    {
        var png = TestPng.Build(Width, Height, 1, colorType: 0, (x, y) => 0, filter: 7);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => PngImage.Create(png, "image 'qr.png'"));

        await Assert.That(exception.Message).IsEqualTo("image 'qr.png' is not a valid PNG image: scanline filter type 7 is not defined.");
    }

    [Test]
    [Arguments(0)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task Png_PassThroughWithAnUndefinedScanlineFilter_ThrowsNamingTheImage(byte colorType)
    {
        var palette = new byte[256 * 3];
        var png = TestPng.Build(Width, Height, 8, colorType, (x, y) => x, palette: colorType == 3 ? palette : null, filter: 5);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => PngImage.Create(png, "image 'photo.png'"));

        await Assert.That(exception.Message).IsEqualTo("image 'photo.png' is not a valid PNG image: scanline filter type 5 is not defined.");
    }

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(4)]
    public async Task Png_PassThroughPaletteIndexBeyondThePalette_ThrowsNamingTheImage(byte filter)
    {
        // Three palette entries; the last pixel of the image uses index 3.
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.Build(
            Width, Height, 8, colorType: 3, (x, y) => x == Width - 1 && y == Height - 1 ? 3 : Sample(x, y, 2), palette, filter: filter);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => PngImage.Create(png, "image 'logo.png'"));

        await Assert.That(exception.Message).IsEqualTo("image 'logo.png' is not a valid PNG image: palette index 3 is out of range (the palette has 3 entries).");
    }

    [Test]
    public async Task Png_PassThroughPaletteWithFilteredRows_KeepsTheOriginalImageData()
    {
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.Build(Width, Height, 8, colorType: 3, (x, y) => Sample(x, y, 2), palette, filter: 4);

        var (image, document) = await ReadBack(PngImage.Create(png, "image"));

        using (document)
        {
            await Assert.That(Name(image.ImageDictionary, "Filter")).IsEqualTo("FlateDecode");
            await Assert.That(await Samples(image)).IsEquivalentTo(Expected(Width, Height, 1, (x, y, _) => Sample(x, y, 2)), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Png_HeaderLargerThanItsImageData_ThrowsWithoutAllocatingThePixels()
    {
        // 7000 x 7000 is under the limit, but the data holds two scanlines: the pixel buffers must not be allocated.
        var png = TestPng.BuildFromScanlines(7000, 7000, 1, colorType: 0, new byte[2 * (1 + 875)]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => PngImage.Create(png, "image 'short.png'"));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(exception.Message).IsEqualTo("image 'short.png' is not a valid PNG image: the image data is shorter than its size requires.");
        await Assert.That(allocated < 10_000_000).IsTrue().Because($"Rejecting the image allocated {allocated} bytes.");
    }

    [Test]
    public async Task Png_PassThroughPaletteHeaderLargerThanItsImageData_ThrowsWithoutAllocatingTheRows()
    {
        // 40,000,000 x 1 is under the limit, but the data holds two bytes: the row buffers must not be allocated.
        var palette = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = TestPng.BuildFromScanlines(40_000_000, 1, 8, colorType: 3, new byte[2], palette);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => PngImage.Create(png, "image 'short.png'"));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(exception.Message).IsEqualTo("image 'short.png' is not a valid PNG image: the image data is shorter than its size requires.");
        await Assert.That(allocated < 10_000_000).IsTrue().Because($"Rejecting the image allocated {allocated} bytes.");
    }

    [Test]
    [Arguments(1)]
    [Arguments(8)]
    public async Task Png_ImageDataThatInflatesFarBeyondTheImage_ReadsOnlyTheImage(int bitDepth)
    {
        // A 17 x 11 image whose IDAT inflates to 64 MB: only the 11 scanlines are inflated (or counted).
        var png = TestPng.BuildFromScanlines(Width, Height, bitDepth, colorType: 0, new byte[64 * 1024 * 1024]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var image = PngImage.Create(png, "image 'bomb.png'");
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(image.Width).IsEqualTo(Width);
        await Assert.That(allocated < 10_000_000).IsTrue().Because($"Preparing the image allocated {allocated} bytes.");
    }

    [Test]
    [Arguments(1, "DeviceGray")]
    [Arguments(3, "DeviceRGB")]
    [Arguments(4, "DeviceCMYK")]
    public async Task Jpeg_ColourSpaceFollowsTheComponentCount(int components, string colorSpace)
    {
        var jpeg = TestJpeg.Build(components, adobe: false);

        var (image, document) = await ReadBack(JpegImage.Create(jpeg, "image"));

        using (document)
        {
            await Assert.That(Name(image.ImageDictionary, "Filter")).IsEqualTo("DCTDecode");
            await Assert.That(Name(image.ImageDictionary, "ColorSpace")).IsEqualTo(colorSpace);
            await Assert.That(image.WidthInSamples).IsEqualTo(200);
            await Assert.That(image.HeightInSamples).IsEqualTo(100);
            await Assert.That(image.ImageDictionary.Data.ContainsKey("Decode")).IsFalse();
            await Assert.That(image.RawBytes.ToArray()).IsEquivalentTo(jpeg, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Jpeg_AdobeCmyk_IsInvertedWithADecodeArray()
    {
        var (image, document) = await ReadBack(JpegImage.Create(TestJpeg.Build(4, adobe: true), "image"));

        using (document)
        {
            await Assert.That(image.Decode).IsEquivalentTo(new double[] { 1d, 0, 1, 0, 1, 0, 1, 0 }, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Jpeg_AdobeRgb_HasNoDecodeArray()
    {
        var (image, document) = await ReadBack(JpegImage.Create(TestJpeg.Build(3, adobe: true), "image"));

        using (document)
        {
            await Assert.That(image.ImageDictionary.Data.ContainsKey("Decode")).IsFalse();
        }
    }

    [Test]
    [Arguments(2, 8, "has 2 colour components")]
    [Arguments(3, 12, "has 12 bits per sample")]
    public async Task Jpeg_Unsupported_ThrowsNamingTheImage(int components, int precision, string expected)
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => JpegImage.Create(TestJpeg.Build(components, adobe: false, precision), "image 'photo.jpg'"));

        await Assert.That(exception.Message).StartsWith("image 'photo.jpg' ", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains(expected, StringComparison.Ordinal);
    }

    [Test]
    [Arguments(0xC1)]
    [Arguments(0xC2)]
    public async Task Jpeg_ExtendedAndProgressiveHuffmanFrames_AreEmbedded(int frameMarker)
    {
        var image = JpegImage.Create(TestJpeg.Build(3, adobe: false, frameMarker: (byte)frameMarker), "image");

        await Assert.That(image.Width).IsEqualTo(200);
    }

    [Test]
    [Arguments(0xC3, "SOF3, lossless")]
    [Arguments(0xC5, "SOF5, hierarchical")]
    [Arguments(0xC6, "SOF6, hierarchical")]
    [Arguments(0xC7, "SOF7, hierarchical")]
    [Arguments(0xC9, "SOF9, arithmetic-coded")]
    [Arguments(0xCA, "SOF10, arithmetic-coded")]
    [Arguments(0xCB, "SOF11, arithmetic-coded")]
    [Arguments(0xCD, "SOF13, hierarchical")]
    [Arguments(0xCE, "SOF14, hierarchical")]
    [Arguments(0xCF, "SOF15, hierarchical")]
    public async Task Jpeg_UnsupportedCodingProcess_ThrowsNamingTheImage(int frameMarker, string expected)
    {
        var jpeg = TestJpeg.Build(3, adobe: false, frameMarker: (byte)frameMarker);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => JpegImage.Create(jpeg, "image 'photo.jpg'"));
        var validation = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read(jpeg, "image 'photo.jpg'"));

        await Assert.That(exception.Message).StartsWith("image 'photo.jpg' uses an unsupported JPEG coding process (" + expected + ")", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("only baseline, extended and progressive Huffman-coded JPEG images are supported", StringComparison.Ordinal);
        await Assert.That(validation.Message).IsEqualTo(exception.Message);
    }

    [Test]
    public async Task Jpeg_HierarchicalWithABaselineFrame_ThrowsNamingTheImage()
    {
        var jpeg = TestJpeg.Build(3, adobe: false, hierarchical: true);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => JpegImage.Create(jpeg, "image 'photo.jpg'"));

        await Assert.That(exception.Message).StartsWith("image 'photo.jpg' uses an unsupported JPEG coding process (hierarchical)", StringComparison.Ordinal);
    }

    [Test]
    public async Task SameBytes_HaveTheSameContentHash()
    {
        var png = TestPng.Build(Width, Height, 8, colorType: 0, (x, y) => x);

        await Assert.That(PngImage.Create([.. png], "b").ContentHash).IsEqualTo(PngImage.Create(png, "a").ContentHash);
        await Assert.That(JpegImage.Create(TestJpeg.Build(3, false), "c").ContentHash).IsNotEqualTo(PngImage.Create(png, "a").ContentHash);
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

    private static async Task<byte[]> Samples(IPdfImage image)
    {
        await Assert.That(image.TryGetBytesAsMemory(out var bytes)).IsTrue();
        return bytes.ToArray();
    }

    /// <summary>Writes the image on a page with <see cref="MinimalPdf"/> and reads it back with PdfPig.</summary>
    private static async Task<(IPdfImage Image, PdfDocument Document)> ReadBack(PdfImage pdfImage)
    {
        var pdf = MinimalPdf.Write((writer, resources) =>
        {
            resources["XObject"] = new PdfDictionary { ["Im1"] = pdfImage.Write(writer) };
            return new PdfContentBuilder().DrawImage("Im1", 72, 600, 100, 50);
        });

        var document = PdfDocument.Open(pdf);
        var image = await Assert.That(document.GetPage(1).GetImages()).HasSingleItem();
        await Assert.That(image.WidthInSamples).IsEqualTo(pdfImage.Width);
        await Assert.That(image.HeightInSamples).IsEqualTo(pdfImage.Height);
        await Assert.That(image.BitsPerComponent).IsEqualTo(8);
        return (image, document);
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
