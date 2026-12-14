using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

public sealed class FontAndAssetValidationTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");
    private static readonly byte[] TrueTypeHeader = [0x00, 0x01, 0x00, 0x00, 0x00, 0x10];
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // Signature and IHDR (300 x 150, 8-bit RGBA): enough for validation, which reads the size.
    private static readonly byte[] PngWithHeader =
        [.. PngHeader, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 1, 44, 0, 0, 0, 150, 8, 6, 0, 0, 0];

    // SOI, APP0 and a SOF0 frame header (200 x 100, 3 components).
    private static readonly byte[] JpegWithFrame =
        [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x64, 0x00, 0xC8, 0x03];

    private const string BrandFontTemplate = """
        ---
        documentTitle: "Fonts"
        fonts:
          "Brand Sans":
            regular: fonts/BrandSans-Regular.ttf
            bold: fonts/BrandSans-Bold.ttf
        theme:
          fontName: "Brand Sans"
        ---

        Hello
        """;

    [Theory]
    [InlineData("Helvetica", "Helvetica")]
    [InlineData("arial", "Helvetica")]
    [InlineData("Times", "Times")]
    [InlineData("Times New Roman", "Times")]
    [InlineData("Courier", "Courier")]
    [InlineData("Courier New", "Courier")]
    [InlineData(null, "Helvetica")]
    [InlineData("", "Helvetica")]
    public void FontRegistry_StandardNames_ResolveToStandardFamilies(string? name, string expected)
    {
        Assert.True(FontRegistry.TryResolve(name, [], out var family));

        Assert.True(family.IsStandard);
        Assert.Equal(expected, family.Standard.ToString());
    }

    [Fact]
    public void FontRegistry_DeclaredFamily_WinsOverStandardName()
    {
        var declared = new DocumentFontFamilySpec { Name = "Arial", Regular = "arial.ttf" };

        Assert.True(FontRegistry.TryResolve("ARIAL", [declared], out var family));

        Assert.False(family.IsStandard);
        Assert.Same(declared, family.Declared);
    }

    [Fact]
    public void FontRegistry_UnknownName_DoesNotResolve()
    {
        Assert.False(FontRegistry.TryResolve("Century Gothic", [], out _));
        var exception = Assert.Throws<InvalidOperationException>(() => FontRegistry.Resolve("Century Gothic", []));
        Assert.Contains("Century Gothic", exception.Message);
    }

    [Fact]
    public void FontRegistry_MissingStyles_FallBackToRegular()
    {
        var family = new DocumentFontFamilySpec { Name = "Brand", Regular = "r.ttf", Bold = "b.ttf" };

        Assert.Equal("r.ttf", FontRegistry.GetFontPath(family, FontStyle.Regular));
        Assert.Equal("b.ttf", FontRegistry.GetFontPath(family, new FontStyle(Bold: true, Italic: false)));
        Assert.Equal("r.ttf", FontRegistry.GetFontPath(family, new FontStyle(Bold: false, Italic: true)));
        Assert.Equal("r.ttf", FontRegistry.GetFontPath(family, new FontStyle(Bold: true, Italic: true)));
    }

    [Theory]
    [InlineData("Helvetica", false, false, "Helvetica")]
    [InlineData("Helvetica", true, true, "HelveticaBoldOblique")]
    [InlineData("Times", false, false, "TimesRoman")]
    [InlineData("Times", true, false, "TimesBold")]
    [InlineData("Courier", false, true, "CourierOblique")]
    public void FontRegistry_StandardFaces_MapToStandard14(
        string family,
        bool bold,
        bool italic,
        string expected)
    {
        Assert.Equal(Enum.Parse<StandardFont>(expected), FontRegistry.GetStandardFont(Enum.Parse<StandardFontFamily>(family), new FontStyle(bold, italic)));
    }

    [Fact]
    public void StandardFontMetrics_Helvetica_UsesAfmWidthsAndBoundingBox()
    {
        var metrics = new StandardFontMetrics(StandardFont.Helvetica);

        Assert.Equal(0.278, metrics.GetAdvanceWidth(' '), 3);
        Assert.Equal(0.931, metrics.Ascent, 3);
        Assert.Equal(-0.225, metrics.Descent, 3);
        Assert.True(metrics.CanRender('A'));
        Assert.True(metrics.CanRender('é'));
        Assert.Equal(0.556, metrics.GetAdvanceWidth('€'), 3);
        Assert.False(metrics.CanRender('Ł'));
        Assert.Throws<InvalidOperationException>(() => metrics.GetAdvanceWidth('Ł'));
    }

    [Fact]
    public void Render_FontsSection_IsParsedIntoTheSpec()
    {
        var renderer = new StubRenderer();
        var fileSystem = SeededFileSystem();
        var service = new TemplateRenderService(renderer, fileSystem);

        service.Render(new RenderOptions(BrandFontTemplate, V("templates", "doc.md"), ParseJson("[{}]"), V("out", "doc.pdf")), TestContext.Current.CancellationToken);

        var font = Assert.Single(renderer.RenderCalls[0].Spec.Fonts);
        Assert.Equal("Brand Sans", font.Name);
        Assert.Equal("fonts/BrandSans-Regular.ttf", font.Regular);
        Assert.Equal("fonts/BrandSans-Bold.ttf", font.Bold);
        Assert.Null(font.Italic);
        Assert.Null(font.BoldItalic);
    }

    [Fact]
    public void Validate_DeclaredFontWithExistingTrueTypeFiles_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), SeededFileSystem());

        var withoutData = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md")));
        var withData = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md"), ParseJson("[{}]")));

        Assert.True(withoutData.IsValid, string.Join(Environment.NewLine, withoutData.Errors));
        Assert.True(withData.IsValid, string.Join(Environment.NewLine, withData.Errors));
    }

    [Fact]
    public void Validate_UnknownFontName_FailsNamingTheFont()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        const string template = """
            ---
            theme:
              fontName: "Brand Sans"
            ---

            Hello
            """;

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md"), ParseJson("[{}]")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("theme.fontName 'Brand Sans'", StringComparison.Ordinal));
    }

    [Fact]
    public void Render_UnknownFontName_ThrowsBeforeWriting()
    {
        var renderer = new StubRenderer();
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        var service = new TemplateRenderService(renderer, fileSystem);
        const string template = """
            ---
            theme:
              fontName: "Century Gothic"
            ---

            Hello
            """;

        var exception = Assert.Throws<DocumentTemplateException>(() => service.Render(
            new RenderOptions(template, V("templates", "doc.md"), ParseJson("[{}]"), V("out", "doc.pdf")), TestContext.Current.CancellationToken));

        Assert.Contains("Century Gothic", exception.Message);
        Assert.Empty(renderer.RenderCalls);
        Assert.False(fileSystem.FileExists(V("out", "doc.pdf")));
    }

    [Fact]
    public void Validate_MissingFontFile_Fails()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Regular.ttf"), TrueTypeHeader);
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);

        var result = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("fonts.Brand Sans.bold", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(new byte[] { 0x4F, 0x54, 0x54, 0x4F }, "CFF outlines")]
    [InlineData(new byte[] { 0x74, 0x74, 0x63, 0x66 }, "collection")]
    [InlineData(new byte[] { 0x77, 0x4F, 0x46, 0x46 }, "not a TrueType font")]
    public void Validate_FontFileThatIsNotTrueType_Fails(byte[] header, string expected)
    {
        var fileSystem = SeededFileSystem();
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Bold.ttf"), header);
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);

        var result = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md")));

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Contains("fonts.Brand Sans.bold", error, StringComparison.Ordinal);
        Assert.Contains(expected, error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_FontFileWithoutTtfExtension_Fails()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        const string template = """
            ---
            fonts:
              Brand:
                regular: brand.otf
            theme:
              fontName: Brand
            ---

            Hello
            """;

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("fonts.Brand.regular must be a TrueType font file (.ttf)", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_FontFamilyWithoutRegular_Fails()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        const string template = """
            ---
            fonts:
              Brand:
                bold: brand-bold.ttf
            ---

            Hello
            """;

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md")));

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.StartsWith("fonts.Brand.regular is required.", error, StringComparison.Ordinal);
        Assert.Contains("at line 3", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("fonts:\n  Brand:\n    light: brand.ttf", "Unsupported font style 'light'")]
    [InlineData("fonts:\n  regular: brand.ttf", "Font declarations must be nested")]
    [InlineData("fonts:\n  Brand:\n    regular:\n      path: brand.ttf", "Unsupported front matter section")]
    public void Validate_MalformedFontsSection_Fails(string frontMatter, string expected)
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var template = $"---\n{frontMatter}\n---\n\nHello\n";

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md")));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_StandardFontWithTextOutsideWinAnsi_FailsWithAHintToDeclareAFont()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        const string template = """
            ---
            theme:
              fontName: Arial
              footerText: "Total in ₹"
            ---

            Merci, {{ name }}!
            """;

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md"), ParseJson("""[{ "name": "Łukasz" }]""")));

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Contains("theme.footerText contains '₹' (U+20B9)", error, StringComparison.Ordinal);
        Assert.Contains("blocks[0].text contains 'Ł' (U+0141)", error, StringComparison.Ordinal);
        Assert.Contains("WinAnsi characters only", error, StringComparison.Ordinal);
        Assert.Contains("declare a TrueType font", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_DeclaredFontWithNonAsciiText_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), SeededFileSystem());

        var result = service.Validate(new TemplateValidationOptions(
            BrandFontTemplate.Replace("Hello", "Factuur € 1.234,50 café garçon", StringComparison.Ordinal),
            V("templates", "doc.md"),
            ParseJson("[{}]")));

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
    }

    [Fact]
    public void Validate_BmpImage_FailsStatingOnlyPngJpegAndSvgAreSupported()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", "logo.bmp"), [0x42, 0x4D, 0x3A, 0x00, 0x00, 0x00, 0x00, 0x00]);
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);
        const string template = """
            :::image path="logo.bmp" width=2.0
            :::
            """;

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md"), ParseJson("[{}]")));

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Contains("blocks[0].imagePath", error, StringComparison.Ordinal);
        Assert.Contains("only PNG, JPEG and SVG images are supported", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("logo.png")]
    [InlineData("photo.jpg")]
    public void Validate_PngAndJpegImages_AreAccepted(string fileName)
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", fileName), fileName.EndsWith(".png", StringComparison.Ordinal) ? PngWithHeader : JpegWithFrame);
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);
        var template = $":::image path=\"{fileName}\" width=2.0\n:::\n";

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md"), ParseJson("[{}]")));

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
    }

    [Fact]
    public void ImageInfo_Png_ReadsSizeFromIhdr()
    {
        byte[] png = [.. PngHeader, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 1, 44, 0, 0, 0, 150, 8, 6, 0, 0, 0];

        var info = ImageInfo.Read(png, "image");

        Assert.Equal(new ImageInfo(ImageFormat.Png, 300, 150, 4), info);
    }

    [Fact]
    public void ImageInfo_Jpeg_ReadsSizeFromStartOfFrame()
    {
        byte[] jpeg =
        [
            0xFF, 0xD8,
            0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, // APP0 with 2 bytes of payload
            0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x64, 0x00, 0xC8, 0x03 // SOF0: precision 8, height 100, width 200
        ];

        var info = ImageInfo.Read(jpeg, "image");

        Assert.Equal(new ImageInfo(ImageFormat.Jpeg, 200, 100, 3), info);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2B, "PDF/A-2b")]
    [InlineData(PdfConformance.PdfA3B, "PDF/A-3b")]
    public void Validate_CmykJpegWithConformance_ReportsTheImage(PdfConformance conformance, string level)
    {
        var template = ImageTemplate("cmyk.jpg", Jpeg(components: 4));

        var result = template.Validate([new { }], new RenderSettings { Conformance = conformance });

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            error => error.Contains("blocks[0].imagePath 'cmyk.jpg' is a CMYK JPEG (4 colour components)", StringComparison.Ordinal) &&
                error.Contains(level, StringComparison.Ordinal));
    }

    [Fact]
    public void Render_CmykJpegWithConformance_ThrowsNamingTheImage()
    {
        // An embedded font, so that the image is the only thing PDF/A rejects.
        var lato = File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("invoices", "fonts", "Lato-Regular.ttf"));
        var template = DocumentTemplate.Parse(
            "---\nfonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: Lato\n---\n\n:::image path=\"cmyk.jpg\" width=2\n:::\n",
            new TemplateOptions
            {
                Name = "doc.md",
                Assets = new InMemoryAssetProvider([new("Lato-Regular.ttf", lato), new("cmyk.jpg", Jpeg(components: 4))])
            });

        var exception = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        Assert.Contains("'cmyk.jpg' is a CMYK JPEG", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4, PdfConformance.None)]
    [InlineData(3, PdfConformance.PdfA2B)]
    [InlineData(1, PdfConformance.PdfA3B)]
    public void Validate_JpegAllowedByTheConformanceLevel_HasNoImageError(int components, PdfConformance conformance)
    {
        var template = ImageTemplate("photo.jpg", Jpeg(components));

        var result = template.Validate([new { }], new RenderSettings { Conformance = conformance });

        Assert.DoesNotContain(result.Errors, error => error.Contains("photo.jpg", StringComparison.Ordinal));
    }

    public static TheoryData<string, byte[], string> ImagesRenderingRejects => new()
    {
        { "deep.jpg", TestJpeg.Build(3, adobe: false, precision: 12), "has 12 bits per sample" },
        { "two.jpg", TestJpeg.Build(2, adobe: false), "has 2 colour components" },
        { "lossless.jpg", TestJpeg.Build(3, adobe: false, frameMarker: 0xC3), "unsupported JPEG coding process" },
        { "rgb4.png", PngIhdr(bitDepth: 4, colorType: 2), "unsupported combination of colour type, bit depth" },
        { "pal16.png", PngIhdr(bitDepth: 16, colorType: 3), "unsupported combination of colour type, bit depth" },
        { "laced.png", PngIhdr(bitDepth: 8, colorType: 2, interlace: 2), "unsupported combination of colour type, bit depth" },
        { "type5.png", PngIhdr(bitDepth: 8, colorType: 5), "unsupported combination of colour type, bit depth" },
    };

    [Theory]
    [MemberData(nameof(ImagesRenderingRejects))]
    public void Validate_ImageHeaderThatRenderingRejects_ReportsTheImage(string fileName, byte[] image, string expected)
    {
        var template = ImageTemplate(fileName, image);

        var result = template.Validate([new { }]);

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            error => error.Contains($"blocks[0].imagePath '{fileName}'", StringComparison.Ordinal) &&
                error.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void ImageInfo_Jpeg_ReadsTheComponentCount()
    {
        Assert.Equal(4, ImageInfo.Read(Jpeg(components: 4), "image").Components);
    }

    [Fact]
    public void ImageInfo_OtherFormat_Throws()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ImageInfo.Read("GIF89a.."u8.ToArray(), "blocks[0].imagePath"));

        Assert.Contains("only PNG, JPEG and SVG", exception.Message, StringComparison.Ordinal);
    }

    // SOI, then a SOF0 frame header: precision 8, 100 x 200 pixels, the given number of components.
    private static byte[] Jpeg(int components) =>
        [0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x64, 0x00, 0xC8, (byte)components];

    // The PNG signature and an IHDR chunk (no CRC, no image data) for a 300 x 150 image.
    private static byte[] PngIhdr(byte bitDepth, byte colorType, byte interlace = 0) =>
        [.. PngHeader, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 1, 44, 0, 0, 0, 150, bitDepth, colorType, 0, 0, interlace];

    private static DocumentTemplate ImageTemplate(string fileName, byte[] image)
    {
        return DocumentTemplate.Parse(
            $":::image path=\"{fileName}\" width=2\n:::\n",
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new(fileName, image)]) });
    }

    private static InMemoryTemplateFileSystem SeededFileSystem()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Regular.ttf"), TrueTypeHeader);
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Bold.ttf"), TrueTypeHeader);
        return fileSystem;
    }

    private static string V(params string[] parts) => Path.Combine([Root, .. parts]);

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
