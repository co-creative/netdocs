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

    [Test]
    [Arguments("Helvetica", "Helvetica")]
    [Arguments("arial", "Helvetica")]
    [Arguments("Times", "Times")]
    [Arguments("Times New Roman", "Times")]
    [Arguments("Courier", "Courier")]
    [Arguments("Courier New", "Courier")]
    [Arguments(null, "Helvetica")]
    [Arguments("", "Helvetica")]
    public async Task FontRegistry_StandardNames_ResolveToStandardFamilies(string? name, string expected)
    {
        await Assert.That(FontRegistry.TryResolve(name, [], out var family)).IsTrue();

        await Assert.That(family.IsStandard).IsTrue();
        await Assert.That(family.Standard.ToString()).IsEqualTo(expected);
    }

    [Test]
    public async Task FontRegistry_DeclaredFamily_WinsOverStandardName()
    {
        var declared = new DocumentFontFamilySpec { Name = "Arial", Regular = "arial.ttf" };

        await Assert.That(FontRegistry.TryResolve("ARIAL", [declared], out var family)).IsTrue();

        await Assert.That(family.IsStandard).IsFalse();
        await Assert.That(family.Declared).IsSameReferenceAs(declared);
    }

    [Test]
    public async Task FontRegistry_UnknownName_DoesNotResolve()
    {
        await Assert.That(FontRegistry.TryResolve("Century Gothic", [], out _)).IsFalse();
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => FontRegistry.Resolve("Century Gothic", []));
        await Assert.That(exception.Message).Contains("Century Gothic");
    }

    [Test]
    public async Task FontRegistry_MissingStyles_FallBackToRegular()
    {
        var family = new DocumentFontFamilySpec { Name = "Brand", Regular = "r.ttf", Bold = "b.ttf" };

        await Assert.That(FontRegistry.GetFontPath(family, FontStyle.Regular)).IsEqualTo("r.ttf");
        await Assert.That(FontRegistry.GetFontPath(family, new FontStyle(Bold: true, Italic: false))).IsEqualTo("b.ttf");
        await Assert.That(FontRegistry.GetFontPath(family, new FontStyle(Bold: false, Italic: true))).IsEqualTo("r.ttf");
        await Assert.That(FontRegistry.GetFontPath(family, new FontStyle(Bold: true, Italic: true))).IsEqualTo("r.ttf");
    }

    [Test]
    [Arguments("Helvetica", false, false, "Helvetica")]
    [Arguments("Helvetica", true, true, "HelveticaBoldOblique")]
    [Arguments("Times", false, false, "TimesRoman")]
    [Arguments("Times", true, false, "TimesBold")]
    [Arguments("Courier", false, true, "CourierOblique")]
    public async Task FontRegistry_StandardFaces_MapToStandard14(
        string family,
        bool bold,
        bool italic,
        string expected)
    {
        await Assert.That(FontRegistry.GetStandardFont(Enum.Parse<StandardFontFamily>(family), new FontStyle(bold, italic))).IsEqualTo(Enum.Parse<StandardFont>(expected));
    }

    [Test]
    public async Task StandardFontMetrics_Helvetica_UsesAfmWidthsAndBoundingBox()
    {
        var metrics = new StandardFontMetrics(StandardFont.Helvetica);

        await Assert.That(Math.Round(metrics.GetAdvanceWidth(' '), 3)).IsEqualTo(Math.Round(0.278, 3));
        await Assert.That(Math.Round(metrics.Ascent, 3)).IsEqualTo(Math.Round(0.931, 3));
        await Assert.That(Math.Round(metrics.Descent, 3)).IsEqualTo(Math.Round(-0.225, 3));
        await Assert.That(metrics.CanRender('A')).IsTrue();
        await Assert.That(metrics.CanRender('é')).IsTrue();
        await Assert.That(Math.Round(metrics.GetAdvanceWidth('€'), 3)).IsEqualTo(Math.Round(0.556, 3));
        await Assert.That(metrics.CanRender('Ł')).IsFalse();
        Assert.ThrowsExactly<InvalidOperationException>(() => metrics.GetAdvanceWidth('Ł'));
    }

    [Test]
    public async Task Render_FontsSection_IsParsedIntoTheSpec()
    {
        var renderer = new StubRenderer();
        var fileSystem = SeededFileSystem();
        var service = new TemplateRenderService(renderer, fileSystem);

        service.Render(new RenderOptions(BrandFontTemplate, V("templates", "doc.md"), ParseJson("[{}]"), V("out", "doc.pdf")), TestContext.Current!.Execution.CancellationToken);

        var font = await Assert.That(renderer.RenderCalls[0].Spec.Fonts).HasSingleItem();
        await Assert.That(font.Name).IsEqualTo("Brand Sans");
        await Assert.That(font.Regular).IsEqualTo("fonts/BrandSans-Regular.ttf");
        await Assert.That(font.Bold).IsEqualTo("fonts/BrandSans-Bold.ttf");
        Assert.Null(font.Italic);
        Assert.Null(font.BoldItalic);
    }

    [Test]
    public async Task Validate_DeclaredFontWithExistingTrueTypeFiles_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), SeededFileSystem());

        var withoutData = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md")));
        var withData = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md"), ParseJson("[{}]")));

        await Assert.That(withoutData.IsValid).IsTrue().Because(string.Join(Environment.NewLine, withoutData.Errors));
        await Assert.That(withData.IsValid).IsTrue().Because(string.Join(Environment.NewLine, withData.Errors));
    }

    [Test]
    public async Task Validate_UnknownFontName_FailsNamingTheFont()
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

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("theme.fontName 'Brand Sans'", StringComparison.Ordinal));
    }

    [Test]
    public async Task Render_UnknownFontName_ThrowsBeforeWriting()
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

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => service.Render(
            new RenderOptions(template, V("templates", "doc.md"), ParseJson("[{}]"), V("out", "doc.pdf")), TestContext.Current!.Execution.CancellationToken));

        await Assert.That(exception.Message).Contains("Century Gothic");
        await Assert.That(renderer.RenderCalls).IsEmpty();
        await Assert.That(fileSystem.FileExists(V("out", "doc.pdf"))).IsFalse();
    }

    [Test]
    public async Task Validate_MissingFontFile_Fails()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Regular.ttf"), TrueTypeHeader);
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);

        var result = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("fonts.Brand Sans.bold", StringComparison.Ordinal));
    }

    [Test]
    [Arguments(new byte[] { 0x4F, 0x54, 0x54, 0x4F }, "can't be read")]
    [Arguments(new byte[] { 0x74, 0x74, 0x63, 0x66 }, "collection")]
    [Arguments(new byte[] { 0x77, 0x4F, 0x46, 0x46 }, "The web font is truncated or damaged.")]
    [Arguments(new byte[] { 0x41, 0x42, 0x43, 0x44 }, "is not a font file (.ttf, .otf, .woff or .woff2)")]
    public async Task Validate_FontFileThatIsNotTrueType_Fails(byte[] header, string expected)
    {
        var fileSystem = SeededFileSystem();
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Bold.ttf"), header);
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);

        var result = service.Validate(new TemplateValidationOptions(BrandFontTemplate, V("templates", "doc.md")));

        await Assert.That(result.IsValid).IsFalse();
        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("fonts.Brand Sans.bold", StringComparison.Ordinal);
        await Assert.That(error).Contains(expected, StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_FontFileWithoutTtfExtension_Fails()
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        const string template = """
            ---
            fonts:
              Brand:
                regular: brand.pfb
            theme:
              fontName: Brand
            ---

            Hello
            """;

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("fonts.Brand.regular must be a font file (.ttf, .otf, .woff or .woff2)", StringComparison.Ordinal));
    }

    [Test]
    public async Task Validate_FontFamilyWithoutRegular_Fails()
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

        await Assert.That(result.IsValid).IsFalse();
        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).StartsWith("fonts.Brand.regular is required.", StringComparison.Ordinal);
        await Assert.That(error).Contains("at line 3", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("fonts:\n  Brand:\n    light: brand.ttf", "Unsupported font style 'light'")]
    [Arguments("fonts:\n  regular: brand.ttf", "Font declarations must be nested")]
    [Arguments("fonts:\n  Brand:\n    regular:\n      path: brand.ttf", "Unsupported front matter section")]
    public async Task Validate_MalformedFontsSection_Fails(string frontMatter, string expected)
    {
        var service = new TemplateRenderService(new StubRenderer(), new InMemoryTemplateFileSystem(Root));
        var template = $"---\n{frontMatter}\n---\n\nHello\n";

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md")));

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains(expected, StringComparison.Ordinal));
    }

    [Test]
    public async Task Validate_StandardFontWithTextOutsideWinAnsi_FailsWithAHintToDeclareAFont()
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

        await Assert.That(result.IsValid).IsFalse();
        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("theme.footerText contains '₹' (U+20B9)", StringComparison.Ordinal);
        await Assert.That(error).Contains("blocks[0].text ('name') contains 'Ł' (U+0141)", StringComparison.Ordinal);
        await Assert.That(error).Contains("WinAnsi characters only", StringComparison.Ordinal);
        await Assert.That(error).Contains("declare a font", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validate_DeclaredFontWithNonAsciiText_IsValid()
    {
        var service = new TemplateRenderService(new StubRenderer(), SeededFileSystem());

        var result = service.Validate(new TemplateValidationOptions(
            BrandFontTemplate.Replace("Hello", "Factuur € 1.234,50 café garçon", StringComparison.Ordinal),
            V("templates", "doc.md"),
            ParseJson("[{}]")));

        await Assert.That(result.IsValid).IsTrue().Because(string.Join(Environment.NewLine, result.Errors));
    }

    [Test]
    public async Task Validate_BmpImage_FailsStatingOnlyPngJpegAndSvgAreSupported()
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", "logo.bmp"), [0x42, 0x4D, 0x3A, 0x00, 0x00, 0x00, 0x00, 0x00]);
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);
        const string template = """
            :::image path="logo.bmp" width=2.0
            :::
            """;

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md"), ParseJson("[{}]")));

        await Assert.That(result.IsValid).IsFalse();
        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("blocks[0].imagePath", StringComparison.Ordinal);
        await Assert.That(error).Contains("only PNG, JPEG and SVG images are supported", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("logo.png")]
    [Arguments("photo.jpg")]
    public async Task Validate_PngAndJpegImages_AreAccepted(string fileName)
    {
        var fileSystem = new InMemoryTemplateFileSystem(Root);
        fileSystem.SeedFile(V("templates", fileName), fileName.EndsWith(".png", StringComparison.Ordinal) ? TestPng.Build(4, 4, 8, 0, (x, y) => x * 60) : TestJpeg.Build(3, adobe: false));
        var service = new TemplateRenderService(new StubRenderer(), fileSystem);
        var template = $":::image path=\"{fileName}\" width=2.0\n:::\n";

        var result = service.Validate(new TemplateValidationOptions(template, V("templates", "doc.md"), ParseJson("[{}]")));

        await Assert.That(result.IsValid).IsTrue().Because(string.Join(Environment.NewLine, result.Errors));
    }

    [Test]
    public async Task ImageInfo_Png_ReadsSizeFromIhdr()
    {
        byte[] png = [.. PngHeader, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 1, 44, 0, 0, 0, 150, 8, 6, 0, 0, 0];

        var info = ImageInfo.Read(png, "image");

        await Assert.That(info).IsEqualTo(new ImageInfo(ImageFormat.Png, 300, 150, 4));
    }

    [Test]
    public async Task ImageInfo_Jpeg_ReadsSizeFromStartOfFrame()
    {
        byte[] jpeg =
        [
            0xFF, 0xD8,
            0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, // APP0 with 2 bytes of payload
            0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x64, 0x00, 0xC8, 0x03 // SOF0: precision 8, height 100, width 200
        ];

        var info = ImageInfo.Read(jpeg, "image");

        await Assert.That(info).IsEqualTo(new ImageInfo(ImageFormat.Jpeg, 200, 100, 3));
    }

    [Test]
    [Arguments(PdfConformance.PdfA2B, "PDF/A-2b")]
    [Arguments(PdfConformance.PdfA3B, "PDF/A-3b")]
    public async Task Validate_CmykJpegWithConformance_ReportsTheImage(PdfConformance conformance, string level)
    {
        var template = ImageTemplate("cmyk.jpg", Jpeg(components: 4));

        var result = template.Validate([new { }], new RenderSettings { Conformance = conformance });

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains("blocks[0].imagePath 'cmyk.jpg' is a CMYK JPEG (4 colour components)", StringComparison.Ordinal) &&
                error.Contains(level, StringComparison.Ordinal));
    }

    [Test]
    public async Task Render_CmykJpegWithConformance_ThrowsNamingTheImage()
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

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        await Assert.That(exception.Message).Contains("'cmyk.jpg' is a CMYK JPEG", StringComparison.Ordinal);
    }

    [Test]
    [Arguments(4, PdfConformance.None)]
    [Arguments(3, PdfConformance.PdfA2B)]
    [Arguments(1, PdfConformance.PdfA3B)]
    public async Task Validate_JpegAllowedByTheConformanceLevel_HasNoImageError(int components, PdfConformance conformance)
    {
        var template = ImageTemplate("photo.jpg", Jpeg(components));

        var result = template.Validate([new { }], new RenderSettings { Conformance = conformance });

        await Assert.That(result.Errors).DoesNotContain(error => error.Contains("photo.jpg", StringComparison.Ordinal));
    }

    public static IEnumerable<Func<(string, byte[], string)>> ImagesRenderingRejects() =>
    [
        () => ("deep.jpg", TestJpeg.Build(3, adobe: false, precision: 12), "has 12 bits per sample"),
        () => ("two.jpg", TestJpeg.Build(2, adobe: false), "has 2 colour components"),
        () => ("lossless.jpg", TestJpeg.Build(3, adobe: false, frameMarker: 0xC3), "unsupported JPEG coding process"),
        () => ("rgb4.png", PngIhdr(bitDepth: 4, colorType: 2), "unsupported combination of colour type, bit depth"),
        () => ("pal16.png", PngIhdr(bitDepth: 16, colorType: 3), "unsupported combination of colour type, bit depth"),
        () => ("laced.png", PngIhdr(bitDepth: 8, colorType: 2, interlace: 2), "unsupported combination of colour type, bit depth"),
        () => ("type5.png", PngIhdr(bitDepth: 8, colorType: 5), "unsupported combination of colour type, bit depth"),
    ];

    [Test]
    [MethodDataSource(nameof(ImagesRenderingRejects))]
    public async Task Validate_ImageHeaderThatRenderingRejects_ReportsTheImage(string fileName, byte[] image, string expected)
    {
        var template = ImageTemplate(fileName, image);

        var result = template.Validate([new { }]);

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors).Contains(error => error.Contains($"blocks[0].imagePath '{fileName}'", StringComparison.Ordinal) &&
                error.Contains(expected, StringComparison.Ordinal));
    }

    [Test]
    public async Task ImageInfo_Jpeg_ReadsTheComponentCount()
    {
        await Assert.That(ImageInfo.Read(Jpeg(components: 4), "image").Components).IsEqualTo(4);
    }

    [Test]
    public async Task ImageInfo_OtherFormat_Throws()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ImageInfo.Read("GIF89a.."u8.ToArray(), "blocks[0].imagePath"));

        await Assert.That(exception.Message).Contains("only PNG, JPEG and SVG", StringComparison.Ordinal);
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
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Regular.ttf"), BrandFileTests.LatoRegular());
        fileSystem.SeedFile(V("templates", "fonts", "BrandSans-Bold.ttf"), BrandFileTests.LatoRegular());
        return fileSystem;
    }

    private static string V(params string[] parts) => Path.Combine([Root, .. parts]);

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
