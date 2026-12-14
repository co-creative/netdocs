using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// PNG variants PdfPig 0.1.16 can't decode itself (grayscale below 8 bits, interlaced indexed colour) render with
/// their pixels and transparency intact; the rest pass through unchanged.
/// </summary>
public sealed class PngImageTests
{
    private const int Width = 17;
    private const int Height = 11;

    public static TheoryData<int, bool, byte> GrayscaleVariants => new()
    {
        { 1, false, 0 }, { 2, false, 0 }, { 4, false, 0 }, { 1, true, 0 }, { 2, true, 0 }, { 4, true, 0 },
        { 4, false, 1 }, { 4, false, 2 }, { 4, false, 3 }, { 4, false, 4 }, { 1, true, 3 }, { 2, true, 4 }
    };

    public static TheoryData<int> IndexedDepths => new() { 1, 2, 4, 8 };

    [Theory]
    [MemberData(nameof(GrayscaleVariants))]
    public void Render_LowBitDepthGrayscalePng_RendersItsGrayLevels(int bitDepth, bool interlaced, byte filter)
    {
        var maximum = (1 << bitDepth) - 1;
        var png = TestPng.Build(Width, Height, bitDepth, colorType: 0, (x, y) => Sample(x, y, maximum), interlaced: interlaced, filter: filter);
        using var scope = new TempDirectory();

        var output = RenderImage(scope, png);

        var rgb = ReadImageRgb(output);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var gray = (byte)(Sample(x, y, maximum) * 255 / maximum);
                Assert.Equal([gray, gray, gray], rgb.AsSpan(((y * Width) + x) * 3, 3).ToArray());
            }
        }
    }

    [Theory]
    [MemberData(nameof(IndexedDepths))]
    public void Render_InterlacedIndexedPng_RendersItsPaletteColours(int bitDepth)
    {
        var maximum = (1 << bitDepth) - 1;
        var palette = Enumerable.Range(0, maximum + 1).SelectMany(i => new[] { (byte)i, (byte)(255 - i), (byte)(i * 3) }).ToArray();
        var png = TestPng.Build(Width, Height, bitDepth, colorType: 3, (x, y) => Sample(x, y, maximum), palette, interlaced: true);
        using var scope = new TempDirectory();

        var output = RenderImage(scope, png);

        var rgb = ReadImageRgb(output);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var index = Sample(x, y, maximum);
                Assert.Equal(palette.AsSpan(index * 3, 3).ToArray(), rgb.AsSpan(((y * Width) + x) * 3, 3).ToArray());
            }
        }
    }

    [Fact]
    public void Render_OneBitGrayscalePngWithTransparentKey_WritesASoftMask()
    {
        var png = TestPng.Build(Width, Height, 1, colorType: 0, (x, y) => Sample(x, y, 1), transparency: [0, 1]);
        using var scope = new TempDirectory();

        var output = RenderImage(scope, png);

        Assert.True(File.ReadAllBytes(output).AsSpan().IndexOf("/SMask"u8) >= 0, "The transparent gray level has no soft mask.");
    }

    [Fact]
    public void Validate_OneBitGrayscalePng_IsValidAndRenders()
    {
        using var scope = new TempDirectory();
        File.WriteAllBytes(Path.Combine(scope.Path, "qr.png"), TestPng.Build(Width, Height, 1, colorType: 0, (x, y) => Sample(x, y, 1)));
        var templatePath = Path.Combine(scope.Path, "template.md");
        const string template = ":::image path=\"qr.png\" width=2\n:::\n";
        using var data = JsonDocument.Parse("[{}]");
        var service = new TemplateRenderService();

        var result = service.Validate(new TemplateValidationOptions(template, templatePath, data.RootElement.Clone()));
        var output = Path.Combine(scope.Path, "output.pdf");
        service.Render(new RenderOptions(template, templatePath, data.RootElement.Clone(), output, Force: true), TestContext.Current.CancellationToken);

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
        Assert.True(File.Exists(output));
    }

    [Theory]
    [InlineData(8, 0, false)]
    [InlineData(1, 3, false)]
    [InlineData(8, 0, true)]
    [InlineData(8, 2, true)]
    public void Normalize_PngThatPdfPigReads_IsReturnedUnchanged(int bitDepth, byte colorType, bool interlaced)
    {
        var palette = colorType == 3 ? new byte[] { 0, 0, 0, 255, 255, 255 } : null;
        var png = TestPng.Build(Width, Height, bitDepth, colorType, (x, y) => Sample(x, y, 1), palette, interlaced: interlaced);

        Assert.Same(png, PngNormalizer.Normalize(png, "image"));
    }

    [Fact]
    public void Normalize_UndefinedScanlineFilter_ThrowsNamingTheImage()
    {
        var png = TestPng.Build(Width, Height, 1, colorType: 0, (x, y) => 0, filter: 7);

        var exception = Assert.Throws<InvalidOperationException>(() => PngNormalizer.Normalize(png, "image 'qr.png'"));

        Assert.Equal("image 'qr.png' is not a valid PNG image: scanline filter type 7 is not defined.", exception.Message);
    }

    [Fact]
    public void Render_PngClaimingMoreThanTheMaximumPixels_ThrowsBeforeDecoding()
    {
        // A file of a few dozen bytes that claims 40000 x 40000 pixels (1.6 gigapixels).
        var png = TestPng.BuildFromScanlines(40000, 40000, 1, colorType: 0, [0, 0]);
        var template = DocumentTemplate.Parse(
            ":::image path=\"huge.png\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new("huge.png", png)]) });

        var before = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.Throws<DocumentTemplateException>(() => template.Render(new { }));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Contains("huge.png", exception.Message, StringComparison.Ordinal);
        Assert.Contains("40000 x 40000 pixels", exception.Message, StringComparison.Ordinal);
        Assert.Contains("at most 50000000 pixels", exception.Message, StringComparison.Ordinal);
        Assert.True(allocated < 10_000_000, $"Rejecting the image allocated {allocated} bytes.");
    }

    [Fact]
    public void Validate_PngClaimingMoreThanTheMaximumPixels_ReportsTheImage()
    {
        var png = TestPng.BuildFromScanlines(40000, 40000, 8, colorType: 2, [0, 0]);
        var template = DocumentTemplate.Parse(
            ":::image path=\"huge.png\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new("huge.png", png)]) });

        var result = template.Validate([new { }]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("huge.png", StringComparison.Ordinal) &&
            error.Contains("at most 50000000 pixels", StringComparison.Ordinal));
    }

    [Fact]
    public void Normalize_HeaderLargerThanItsImageData_ThrowsWithoutAllocatingThePixels()
    {
        // 7000 x 7000 is under the limit, but the data holds two scanlines: the 49 MB pixel buffer must not be allocated.
        var png = TestPng.BuildFromScanlines(7000, 7000, 1, colorType: 0, new byte[2 * (1 + 875)]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.Throws<InvalidOperationException>(() => PngNormalizer.Normalize(png, "image 'short.png'"));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal("image 'short.png' is not a valid PNG image: the image data is shorter than its size requires.", exception.Message);
        Assert.True(allocated < 10_000_000, $"Rejecting the image allocated {allocated} bytes.");
    }

    [Fact]
    public void Normalize_ImageDataThatInflatesFarBeyondTheImage_ReadsOnlyTheImage()
    {
        // A 17 x 11 image whose IDAT inflates to 64 MB: only the 11 scanlines are inflated; the rest is ignored.
        var stride = 1 + ((Width + 7) / 8);
        var scanlines = new byte[64 * 1024 * 1024];
        var png = TestPng.BuildFromScanlines(Width, Height, 1, colorType: 0, scanlines);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var normalized = PngNormalizer.Normalize(png, "image 'bomb.png'");
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.NotSame(png, normalized);
        Assert.True(allocated < 10_000_000, $"Normalizing the image allocated {allocated} bytes ({Height * stride} bytes of scanlines).");
    }

    private static int Sample(int x, int y, int maximum) => ((x * 7) + (y * 3)) % (maximum + 1);

    private static string RenderImage(TempDirectory scope, byte[] png)
    {
        File.WriteAllBytes(Path.Combine(scope.Path, "image.png"), png);
        var templatePath = Path.Combine(scope.Path, "template.md");
        const string template = ":::image path=\"image.png\" width=2\n:::\n";
        var output = Path.Combine(scope.Path, "output.pdf");

        using var data = JsonDocument.Parse("[{}]");
        new TemplateRenderService().Render(new RenderOptions(template, templatePath, data.RootElement.Clone(), output, Force: true));
        return output;
    }

    // The decoded samples of the single image on page 1 (PdfPig writes PNGs as 8-bit DeviceRGB).
    private static byte[] ReadImageRgb(string output)
    {
        using var pdf = PdfDocument.Open(output);
        var image = Assert.Single(pdf.GetPage(1).GetImages());
        Assert.Equal(Width, image.WidthInSamples);
        Assert.Equal(Height, image.HeightInSamples);
        Assert.True(image.TryGetBytesAsMemory(out var bytes));
        Assert.Equal(Width * Height * 3, bytes.Length);
        return bytes.ToArray();
    }
}

/// <summary>A minimal PNG encoder for tests: every colour type and bit depth, optional Adam7 interlacing.</summary>
internal static class TestPng
{
    private static readonly (int X, int Y, int Dx, int Dy)[] Adam7 =
        [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];

    public static byte[] Build(
        int width,
        int height,
        int bitDepth,
        byte colorType,
        Func<int, int, int> sample,
        byte[]? palette = null,
        byte[]? transparency = null,
        bool interlaced = false,
        byte filter = 0,
        Func<int, int, int, int>? channelSample = null)
    {
        var channels = colorType switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        using var raw = new MemoryStream();
        foreach (var (startX, startY, stepX, stepY) in interlaced ? Adam7 : [(0, 0, 1, 1)])
        {
            var passWidth = (width - startX + stepX - 1) / stepX;
            var passHeight = (height - startY + stepY - 1) / stepY;
            if (passWidth <= 0 || passHeight <= 0)
            {
                continue;
            }

            var previous = new byte[((passWidth * channels * bitDepth) + 7) / 8];
            for (var row = 0; row < passHeight; row++)
            {
                var line = new byte[((passWidth * channels * bitDepth) + 7) / 8];
                for (var column = 0; column < passWidth; column++)
                {
                    var x = startX + (column * stepX);
                    var y = startY + (row * stepY);
                    for (var channel = 0; channel < channels; channel++)
                    {
                        var value = channelSample?.Invoke(x, y, channel) ?? sample(x, y);
                        var bit = ((column * channels) + channel) * bitDepth;
                        if (bitDepth == 16)
                        {
                            line[bit / 8] = (byte)(value >> 8);
                            line[(bit / 8) + 1] = (byte)value;
                        }
                        else
                        {
                            line[bit / 8] |= (byte)(value << (8 - bitDepth - (bit % 8)));
                        }
                    }
                }

                raw.WriteByte(filter);
                raw.Write(Filter(filter, line, previous, Math.Max(1, channels * bitDepth / 8)));
                previous = line;
            }
        }

        return BuildFromScanlines(width, height, bitDepth, colorType, raw.ToArray(), palette, transparency, interlaced);
    }

    /// <summary>A PNG whose IDAT holds <paramref name="scanlines"/> as given, whatever the header says.</summary>
    public static byte[] BuildFromScanlines(
        int width,
        int height,
        int bitDepth,
        byte colorType,
        byte[] scanlines,
        byte[]? palette = null,
        byte[]? transparency = null,
        bool interlaced = false)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = (byte)bitDepth;
        header[9] = colorType;
        header[12] = (byte)(interlaced ? 1 : 0);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(scanlines);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR", header);
        if (palette is not null)
        {
            WriteChunk(png, "PLTE", palette);
        }

        if (transparency is not null)
        {
            WriteChunk(png, "tRNS", transparency);
        }

        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    // Applies PNG filter type 0-4; any other type leaves the bytes as they are (an invalid file).
    private static byte[] Filter(byte filter, byte[] line, byte[] previous, int unit)
    {
        var filtered = new byte[line.Length];
        for (var i = 0; i < line.Length; i++)
        {
            int left = i >= unit ? line[i - unit] : 0;
            int up = previous[i];
            int upLeft = i >= unit ? previous[i - unit] : 0;
            var predictor = filter switch
            {
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                4 => Paeth(left, up, upLeft),
                _ => 0
            };
            filtered[i] = (byte)(line[i] - predictor);
        }

        return filtered;
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        var estimate = left + up - upLeft;
        var distanceLeft = Math.Abs(estimate - left);
        var distanceUp = Math.Abs(estimate - up);
        var distanceUpLeft = Math.Abs(estimate - upLeft);
        return distanceLeft <= distanceUp && distanceLeft <= distanceUpLeft ? left : distanceUp <= distanceUpLeft ? up : upLeft;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeAndData = new byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(typeAndData, 0);
        data.CopyTo(typeAndData, 4);

        var buffer = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        stream.Write(buffer);
        stream.Write(typeAndData);
        BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc32(typeAndData));
        stream.Write(buffer);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }
}
