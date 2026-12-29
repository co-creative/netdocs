using System.Diagnostics.CodeAnalysis;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.IO;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The "Asset providers" requirement of specs/document-generation/spec.md.</summary>
public sealed class AssetProviderTests
{
    private const string ImageTemplate = "Intro\n\n:::image path=\"{{ qrImage }}\" width=2\n:::\n";

    private static readonly byte[] Png = TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * 30);

    [Test]
    public async Task ImageFromTheRecord_PngDataUri_IsRenderedWithoutTheProvider()
    {
        var provider = new CountingProvider();
        var template = DocumentTemplate.Parse(ImageTemplate, new TemplateOptions { Assets = provider });

        var bytes = template.Render(new { qrImage = "data:image/png;base64," + Convert.ToBase64String(Png) });

        using var pdf = PdfDocument.Open(bytes);
        var image = await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
        await Assert.That(image.WidthInSamples).IsEqualTo(4);
        await Assert.That(provider.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task DataUri_Jpeg_IsAccepted()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x64, 0x00, 0xC8, 0x03];
        var template = DocumentTemplate.Parse(ImageTemplate);

        var result = template.Validate([new { qrImage = "data:image/jpeg;base64," + Convert.ToBase64String(jpeg) }]);

        await Assert.That(result.IsValid).IsTrue().Because(string.Join(Environment.NewLine, result.Errors));
    }

    [Test]
    [Arguments("data:image/gif;base64,R0lGODlhAQABAAAAACw=", "only image/png, image/jpeg and image/svg+xml")]
    [Arguments("data:image/png,plain", "without ';base64'")]
    [Arguments("data:image/png;base64,***", "invalid base64")]
    [Arguments("data:image/png;base64,", "without data")]
    [Arguments("data:image/png;base64,R0lGODlhAQABAAAAACw=", "only PNG, JPEG and SVG")]
    public async Task DataUri_Invalid_FailsNamingTheBlockLineAndRecord(string uri, string expected)
    {
        var template = DocumentTemplate.Parse(ImageTemplate, new TemplateOptions { Name = "doc.md" });

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { qrImage = uri }, new RenderSettings { RecordId = "R-1" }));

        await Assert.That(exception.Message).Contains(expected);
        await Assert.That(exception.Message).Contains("'doc.md' at line 3");
        await Assert.That(exception.Message).Contains("record 'R-1'");
    }

    [Test]
    public async Task InMemoryProvider_SuppliesImagesAndFonts()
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
        await Assert.That(page.GetImages()).HasSingleItem();
        await Assert.That(page.Text).Contains("Hello Zoë");
        foreach (var letter in page.Letters)
        {
            await Assert.That(letter.FontName).Contains("Lato", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task InMemoryProvider_MatchesNamesCaseInsensitively_AndRejectsDuplicates()
    {
        var provider = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["Images/Logo.png"] = Png });

        await Assert.That(provider.TryOpen("./images\\logo.PNG", out var stream)).IsTrue();
        stream!.Dispose();
        await Assert.That(provider.TryOpen("other.png", out _)).IsFalse();
        Assert.ThrowsExactly<ArgumentException>(() => new InMemoryAssetProvider(
            [new("a.png", Png), new("./A.png", Png)]));
    }

    [Test]
    public async Task FontsFromEmbeddedResources_AreEmbeddedWithoutTheFileSystem()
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
        foreach (var letter in pdf.GetPage(1).Letters)
        {
            await Assert.That(letter.FontName).Contains("Lato", StringComparison.Ordinal);
        }
        await Assert.That(bytes.AsSpan().IndexOf("/FontFile2"u8) >= 0).IsTrue().Because("The TrueType font is not embedded.");
        await Assert.That(Directory.GetFileSystemEntries(scope.Path)).IsEmpty();
    }

    [Test]
    [Arguments("fonts/Lato-Regular.ttf", true)]
    [Arguments("./fonts/Lato-Regular.ttf", true)]
    [Arguments("FONTS\\lato-regular.TTF", true)]
    [Arguments("../Resources/fonts/Lato-Regular.ttf", false)]
    [Arguments("fonts/Missing.ttf", false)]
    [Arguments("", false)]
    public async Task EmbeddedResourceProvider_ResolvesPathsUnderItsPrefix(string path, bool found)
    {
        var provider = new EmbeddedResourceAssetProvider(typeof(AssetProviderTests).Assembly, "Net.Code.Pdf.UnitTests.Resources");

        await Assert.That(provider.TryResolve(path, out var name)).IsEqualTo(found);
        if (found)
        {
            await Assert.That(name).IsEqualTo("Net.Code.Pdf.UnitTests.Resources.fonts.Lato-Regular.ttf");
        }
    }

    [Test]
    public async Task EmbeddedResourceProvider_RootedPath_IsNotResolved()
    {
        var provider = new EmbeddedResourceAssetProvider(typeof(AssetProviderTests).Assembly);

        await Assert.That(provider.TryResolve(Path.GetFullPath("fonts/Lato-Regular.ttf"), out _)).IsFalse();
        await Assert.That(provider.TryResolve("Net.Code.Pdf.UnitTests.Resources.fonts.Lato-Regular.ttf", out _)).IsTrue();
    }

    [Test]
    public async Task DirectoryProvider_PathsCannotEscapeTheRoot()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        Directory.CreateDirectory(Path.Combine(root, "templates"));
        Directory.CreateDirectory(Path.Combine(root, "assets"));
        File.WriteAllBytes(Path.Combine(root, "assets", "logo.png"), Png);
        File.WriteAllBytes(Path.Combine(scope.Path, "secret.png"), Png);

        var provider = new DirectoryAssetProvider(root, "templates");

        await Assert.That(provider.TryOpen("../assets/logo.png", out var stream)).IsTrue();
        stream!.Dispose();
        await Assert.That(provider.TryOpen("../../secret.png", out _)).IsFalse();
        await Assert.That(provider.TryOpen(Path.Combine(scope.Path, "secret.png"), out _)).IsFalse();
        await Assert.That(provider.TryOpen("../assets/missing.png", out _)).IsFalse();
        await Assert.That(provider.TryOpen(Path.Combine(root, "assets", "logo.png"), out var absolute)).IsTrue();
        absolute!.Dispose();
    }

    [Test]
    public void DirectoryProvider_BaseOutsideTheRoot_Throws()
    {
        using var scope = new TempDirectory();

        Assert.ThrowsExactly<ArgumentException>(() => new DirectoryAssetProvider(Path.Combine(scope.Path, "a"), Path.Combine(scope.Path, "b")));
    }

    [Test]
    public async Task DirectoryProvider_SiblingWithTheSamePrefix_IsOutsideTheRoot()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "assets")).FullName;
        var sibling = Directory.CreateDirectory(Path.Combine(scope.Path, "assets-private")).FullName;
        File.WriteAllBytes(Path.Combine(sibling, "secret.png"), Png);

        var provider = new DirectoryAssetProvider(root);

        await Assert.That(provider.TryOpen("../assets-private/secret.png", out _)).IsFalse();
    }

    [Test]
    public async Task MissingAsset_FailsNamingThePathAndTheRecord()
    {
        var template = DocumentTemplate.Parse(
            ImageTemplate,
            new TemplateOptions { Name = "doc.md", Assets = new InMemoryAssetProvider([new("other.png", Png)]) });

        var result = template.Validate([new { qrImage = "other.png" }, new { qrImage = "qr/missing.png" }]);

        var error = await Assert.That(result.Errors).HasSingleItem();
        await Assert.That(error).Contains("qr/missing.png");
        await Assert.That(error).Contains("record 2");
        await Assert.That(error).Contains("line 3");
    }

    [Test]
    public async Task CustomProvider_IsUsedForImages()
    {
        var provider = new CountingProvider { Image = Png };
        var template = DocumentTemplate.Parse(ImageTemplate, new TemplateOptions { Assets = provider });

        using var pdf = PdfDocument.Open(template.Render(new { qrImage = "anything" }));

        await Assert.That(pdf.GetPage(1).GetImages()).HasSingleItem();
        await Assert.That(provider.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task ReplacedImage_IsUsedForTheNextDocument()
    {
        var provider = new CountingProvider { Image = Png };
        var template = DocumentTemplate.Parse(":::image path=\"logo.png\" width=2\n:::\n\n:::image path=\"logo.png\" width=3\n:::\n", new TemplateOptions { Assets = provider });

        var before = template.Render(new { });
        await Assert.That(provider.Calls).IsEqualTo(1);
        provider.Image = TestPng.Build(4, 4, 8, 0, (x, y) => x * 60);
        var after = template.Render(new { });

        await Assert.That(provider.Calls).IsEqualTo(2);
        await Assert.That(after.AsSpan().SequenceEqual(before)).IsFalse();
        await Assert.That(after.AsSpan().SequenceEqual(template.Render(new { }))).IsTrue();
    }

    [Test]
    public async Task Run_KeepsOnlyTheImagesTheTemplateNames()
    {
        var provider = new CountingProvider { Image = Png };
        var images = DocumentTemplate.Parse("Intro", new TemplateOptions { Assets = provider }).StartRun();

        var logo = images.Read("logo.png", "logo", fromData: false);
        var photo = images.Read("photo.png", "photo", fromData: true);

        await Assert.That(images.Get("logo.png")).IsSameReferenceAs(logo);
        await Assert.That(images.Get("photo.png")).IsNotSameReferenceAs(photo);
        await Assert.That(provider.Calls).IsEqualTo(3);
    }

    // The template may name a file outside the asset root of the data; a record can't reach it through the kept image.
    [Test]
    public async Task KeptImage_IsStillCheckedForAPathFromTheRecord()
    {
        using var directory = new TempDirectory();
        var templates = Directory.CreateDirectory(Path.Combine(directory.Path, "templates")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(directory.Path, "logo.png"), Png);
        var template = DocumentTemplate.Create(
            ":::image path=\"../logo.png\" width=2\n:::\n\n:::image path=\"{{ logo }}\" width=2\n:::\n",
            "doc.md",
            new FileSystemAssetProvider(new TemplateFileSystem(), templates, assetRoot: null));

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { logo = "../logo.png" }));

        await Assert.That(exception.Message).Contains("comes from the record and resolves outside the asset root");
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

        public byte[]? Image { get; set; }

        public int Calls => Volatile.Read(ref _calls);

        public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
        {
            Interlocked.Increment(ref _calls);
            stream = Image is null ? null : new MemoryStream(Image, writable: false);
            return stream is not null;
        }
    }
}
