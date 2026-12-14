using System.Diagnostics.CodeAnalysis;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The "Asset providers" requirement of specs/document-generation/spec.md.</summary>
public sealed class AssetProviderTests
{
    private const string ImageTemplate = "Intro\n\n:::image path=\"{{ qrImage }}\" width=2\n:::\n";

    private static readonly byte[] Png = TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * 30);

    [Fact]
    public void ImageFromTheRecord_PngDataUri_IsRenderedWithoutTheProvider()
    {
        var provider = new CountingProvider();
        var template = DocumentTemplate.Parse(ImageTemplate, new TemplateOptions { Assets = provider });

        var bytes = template.Render(new { qrImage = "data:image/png;base64," + Convert.ToBase64String(Png) });

        using var pdf = PdfDocument.Open(bytes);
        var image = Assert.Single(pdf.GetPage(1).GetImages());
        Assert.Equal(4, image.WidthInSamples);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public void DataUri_Jpeg_IsAccepted()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x64, 0x00, 0xC8, 0x03];
        var template = DocumentTemplate.Parse(ImageTemplate);

        var result = template.Validate([new { qrImage = "data:image/jpeg;base64," + Convert.ToBase64String(jpeg) }]);

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
    }

    [Theory]
    [InlineData("data:image/gif;base64,R0lGODlhAQABAAAAACw=", "only image/png, image/jpeg and image/svg+xml")]
    [InlineData("data:image/png,plain", "without ';base64'")]
    [InlineData("data:image/png;base64,***", "invalid base64")]
    [InlineData("data:image/png;base64,", "without data")]
    [InlineData("data:image/png;base64,R0lGODlhAQABAAAAACw=", "only PNG, JPEG and SVG")]
    public void DataUri_Invalid_FailsNamingTheBlockLineAndRecord(string uri, string expected)
    {
        var template = DocumentTemplate.Parse(ImageTemplate, new TemplateOptions { Name = "doc.md" });

        var exception = Assert.Throws<DocumentTemplateException>(
            () => template.Render(new { qrImage = uri }, new RenderSettings { RecordId = "R-1" }));

        Assert.Contains(expected, exception.Message);
        Assert.Contains("'doc.md' at line 3", exception.Message);
        Assert.Contains("record 'R-1'", exception.Message);
    }

    [Fact]
    public void InMemoryProvider_SuppliesImagesAndFonts()
    {
        const string template = """
            ---
            fonts:
              Lato:
                regular: fonts/Lato-Regular.ttf
            theme:
              fontName: Lato
            ---

            :::image path="images/logo.png" width=2
            :::

            Hello {{ name }}
            """;
        var assets = new InMemoryAssetProvider(new Dictionary<string, byte[]>
        {
            ["images/logo.png"] = Png,
            ["./fonts\\Lato-Regular.ttf"] = LatoRegular()
        });

        var bytes = DocumentTemplate.Parse(template, new TemplateOptions { Assets = assets }).Render(new { name = "Zoë" });

        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        Assert.Single(page.GetImages());
        Assert.Contains("Hello Zoë", page.Text);
        Assert.All(page.Letters, letter => Assert.Contains("Lato", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void InMemoryProvider_MatchesNamesCaseInsensitively_AndRejectsDuplicates()
    {
        var provider = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["Images/Logo.png"] = Png });

        Assert.True(provider.TryOpen("./images\\logo.PNG", out var stream));
        stream.Dispose();
        Assert.False(provider.TryOpen("other.png", out _));
        Assert.Throws<ArgumentException>(() => new InMemoryAssetProvider(
            [new("a.png", Png), new("./A.png", Png)]));
    }

    [Fact]
    public void FontsFromEmbeddedResources_AreEmbeddedWithoutTheFileSystem()
    {
        const string template = """
            ---
            fonts:
              Lato:
                regular: fonts/Lato-Regular.ttf
            theme:
              fontName: Lato
            ---

            Hello
            """;
        var assets = new EmbeddedResourceAssetProvider(typeof(AssetProviderTests).Assembly, "Net.Code.Pdf.UnitTests.Resources");

        // Rendered from another working directory: nothing is read relative to the file system.
        using var scope = new TempDirectory();
        var bytes = DocumentTemplate.Parse(template, new TemplateOptions { Assets = assets }).Render(new { });

        using var pdf = PdfDocument.Open(bytes);
        Assert.All(pdf.GetPage(1).Letters, letter => Assert.Contains("Lato", letter.FontName, StringComparison.Ordinal));
        Assert.True(bytes.AsSpan().IndexOf("/FontFile2"u8) >= 0, "The TrueType font is not embedded.");
        Assert.Empty(Directory.GetFileSystemEntries(scope.Path));
    }

    [Theory]
    [InlineData("fonts/Lato-Regular.ttf", true)]
    [InlineData("./fonts/Lato-Regular.ttf", true)]
    [InlineData("FONTS\\lato-regular.TTF", true)]
    [InlineData("../Resources/fonts/Lato-Regular.ttf", false)]
    [InlineData("fonts/Missing.ttf", false)]
    [InlineData("", false)]
    public void EmbeddedResourceProvider_ResolvesPathsUnderItsPrefix(string path, bool found)
    {
        var provider = new EmbeddedResourceAssetProvider(typeof(AssetProviderTests).Assembly, "Net.Code.Pdf.UnitTests.Resources");

        Assert.Equal(found, provider.TryResolve(path, out var name));
        if (found)
        {
            Assert.Equal("Net.Code.Pdf.UnitTests.Resources.fonts.Lato-Regular.ttf", name);
        }
    }

    [Fact]
    public void EmbeddedResourceProvider_RootedPath_IsNotResolved()
    {
        var provider = new EmbeddedResourceAssetProvider(typeof(AssetProviderTests).Assembly);

        Assert.False(provider.TryResolve(Path.GetFullPath("fonts/Lato-Regular.ttf"), out _));
        Assert.True(provider.TryResolve("Net.Code.Pdf.UnitTests.Resources.fonts.Lato-Regular.ttf", out _));
    }

    [Fact]
    public void DirectoryProvider_PathsCannotEscapeTheRoot()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        Directory.CreateDirectory(Path.Combine(root, "templates"));
        Directory.CreateDirectory(Path.Combine(root, "assets"));
        File.WriteAllBytes(Path.Combine(root, "assets", "logo.png"), Png);
        File.WriteAllBytes(Path.Combine(scope.Path, "secret.png"), Png);

        var provider = new DirectoryAssetProvider(root, "templates");

        Assert.True(provider.TryOpen("../assets/logo.png", out var stream));
        stream.Dispose();
        Assert.False(provider.TryOpen("../../secret.png", out _));
        Assert.False(provider.TryOpen(Path.Combine(scope.Path, "secret.png"), out _));
        Assert.False(provider.TryOpen("../assets/missing.png", out _));
        Assert.True(provider.TryOpen(Path.Combine(root, "assets", "logo.png"), out var absolute));
        absolute.Dispose();
    }

    [Fact]
    public void DirectoryProvider_BaseOutsideTheRoot_Throws()
    {
        using var scope = new TempDirectory();

        Assert.Throws<ArgumentException>(() => new DirectoryAssetProvider(Path.Combine(scope.Path, "a"), Path.Combine(scope.Path, "b")));
    }

    [Fact]
    public void DirectoryProvider_SiblingWithTheSamePrefix_IsOutsideTheRoot()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "assets")).FullName;
        var sibling = Directory.CreateDirectory(Path.Combine(scope.Path, "assets-private")).FullName;
        File.WriteAllBytes(Path.Combine(sibling, "secret.png"), Png);

        var provider = new DirectoryAssetProvider(root);

        Assert.False(provider.TryOpen("../assets-private/secret.png", out _));
    }

    [Fact]
    public void MissingAsset_FailsNamingThePathAndTheRecord()
    {
        var template = DocumentTemplate.Parse(
            ImageTemplate,
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new("other.png", Png)]) });

        var result = template.Validate([new { qrImage = "other.png" }, new { qrImage = "qr/missing.png" }]);

        var error = Assert.Single(result.Errors);
        Assert.Contains("qr/missing.png", error);
        Assert.Contains("record 2", error);
        Assert.Contains("line 3", error);
    }

    [Fact]
    public void CustomProvider_IsUsedForImages()
    {
        var provider = new CountingProvider { Image = Png };
        var template = DocumentTemplate.Parse(ImageTemplate, new TemplateOptions { Assets = provider });

        using var pdf = PdfDocument.Open(template.Render(new { qrImage = "anything" }));

        Assert.Single(pdf.GetPage(1).GetImages());
        Assert.True(provider.Calls > 0);
    }

    private static byte[] LatoRegular()
    {
        using var stream = typeof(AssetProviderTests).Assembly
            .GetManifestResourceStream("Net.Code.Pdf.UnitTests.Resources.fonts.Lato-Regular.ttf")!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private sealed class CountingProvider : IAssetProvider
    {
        private int _calls;

        public byte[]? Image { get; init; }

        public int Calls => Volatile.Read(ref _calls);

        public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
        {
            Interlocked.Increment(ref _calls);
            stream = Image is null ? null : new MemoryStream(Image, writable: false);
            return stream is not null;
        }
    }
}
