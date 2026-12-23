using System.Text;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Diagnostics;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

public sealed class BrandFileTests
{
    private const string Acme = """
        page:
          size: A4
          marginsCm: [2, 2, 2, 2]
        theme:
          fontSize: 10
          accentColor: "#C8102E"
          footerText: "Acme"
        """;

    [Test]
    public async Task BrandWithFonts_EmbedsTheFontRelativeToTheBrandFile()
    {
        var assets = Assets(
            ("brand/acme.yml", "fonts:\n  Lato:\n    regular: fonts/Lato-Regular.ttf\ntheme:\n  fontName: Lato\n"),
            ("brand/fonts/Lato-Regular.ttf", LatoRegular()));

        var template = DocumentTemplate.Parse("---\nbrand: brand/acme.yml\n---\nHello", Options(assets));

        using var pdf = PdfDocument.Open(template.Render(new { }));
        var letters = pdf.GetPage(1).Letters.Where(letter => !string.IsNullOrWhiteSpace(letter.Value)).ToList();
        await Assert.That(string.Concat(letters.Select(letter => letter.Value))).IsEqualTo("Hello1/1");
        foreach (var letter in letters)
        {
            await Assert.That(letter.FontName).Contains("Lato", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task BrandValues_RenderAsTheSameValuesInTheTemplate()
    {
        const string body = "# Heading\n\nSee [the site](https://example.com).\n";
        var branded = DocumentTemplate.Parse($"---\nbrand: acme.yml\n---\n{body}", Options(Assets(("acme.yml", Acme))));
        var inline = DocumentTemplate.Parse($"---\n{Acme}\n---\n{body}", Options(Assets()));

        await Assert.That(branded.Render(new { })).IsEquivalentTo(inline.Render(new { }), CollectionOrdering.Matching);
        await Assert.That(branded.Warnings).IsEmpty();
    }

    [Test]
    public async Task BrandValues_ApplyAndRecordTheirSource()
    {
        var definition = Compile("---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n---\nBody", Assets(("acme.yml", Acme)));

        await Assert.That(definition.Theme!.AccentColor).IsEqualTo("#C8102E");
        await Assert.That(definition.Theme.FontSize).IsEqualTo(11);
        await Assert.That(definition.Theme.FooterText).IsEqualTo("Acme");
        await Assert.That(definition.Page!.MarginLeftCm).IsEqualTo(2);
        await Assert.That(definition.Brand).IsEqualTo(new TemplateBrand("acme.yml", 2, false, definition.Brand!.KeyLines));

        var effective = EffectiveLook.Of(definition).ToDictionary(value => value.Key);
        await Assert.That((effective["theme.fontSize"].Value, effective["theme.fontSize"].Source, effective["theme.fontSize"].Line)).IsEqualTo(("11", LookSource.Template, 4));
        await Assert.That((effective["theme.accentColor"].Value, effective["theme.accentColor"].Source, effective["theme.accentColor"].Line)).IsEqualTo(("#C8102E", LookSource.Brand, 6));
        await Assert.That((effective["theme.fontName"].Value, effective["theme.fontName"].Source)).IsEqualTo(("Helvetica", LookSource.Default));
        await Assert.That(EffectiveLook.Describe(effective["theme.accentColor"], definition.Brand)).IsEqualTo("brand acme.yml");
    }

    [Test]
    public async Task BrandFallbackFonts_AreReplacedByTheTemplatesList()
    {
        var assets = Assets(("acme.yml", "theme:\n  fallbackFonts: [Brand Sans]\n"));

        var branded = Compile("---\nbrand: acme.yml\n---\nBody", assets);
        var own = Compile("---\nbrand: acme.yml\ntheme:\n  fallbackFonts: [Own Sans, \"Other\"]\n---\nBody", assets);

        await Assert.That(branded.Theme!.FallbackFonts).IsEquivalentTo(["Brand Sans"], CollectionOrdering.Matching);
        await Assert.That(own.Theme!.FallbackFonts).IsEquivalentTo(["Own Sans", "Other"], CollectionOrdering.Matching);
        var effective = EffectiveLook.Of(own).ToDictionary(value => value.Key);
        await Assert.That((effective["theme.fallbackFonts"].Value, effective["theme.fallbackFonts"].Source)).IsEqualTo(("[Own Sans, Other]", LookSource.Template));
        await Assert.That(EffectiveLook.Of(Compile("---\n---\nBody", Assets())).Single(value => value.Key == "theme.fallbackFonts").Value).IsEqualTo("(none)");
    }

    [Test]
    public async Task Override_IsWarnedWithBothValuesAndAnUnsafeFix()
    {
        var template = DocumentTemplate.Parse(
            "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n---\nBody",
            Options(Assets(("acme.yml", Acme))));

        var warning = await Assert.That(template.Warnings).HasSingleItem();
        await Assert.That(warning.Code).IsEqualTo("BRAND_OVERRIDE");
        await Assert.That((warning.Line, warning.Column, warning.EndLine, warning.EndColumn)).IsEqualTo((4, 3, 4, 15));
        await Assert.That(warning.Message).Contains("theme.fontSize is 11 here and 10 in the brand (line 5)", StringComparison.Ordinal);
        await Assert.That(warning.Message).Contains("'acme.yml'", StringComparison.Ordinal);
        var fix = await Assert.That(warning.Fixes).HasSingleItem();
        await Assert.That(fix.Safe).IsFalse();
    }

    [Test]
    public async Task OverrideFix_RemovesTheKeyAndItsEmptySection_AndTheTemplateStillParses()
    {
        var assets = Assets(("acme.yml", Acme));
        const string text = "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\nculture: nl-BE\n---\nBody\n";

        var result = TemplateFixer.Apply(text, includeUnsafe: true, source => TemplateFixer.Diagnose(source, "t.md", assets));

        await Assert.That(result.Text).IsEqualTo("---\nbrand: acme.yml\nculture: nl-BE\n---\nBody\n");
        await Assert.That(DocumentTemplate.Parse(result.Text, Options(assets)).Warnings).IsEmpty();
    }

    [Test]
    public async Task OverrideFix_KeepsASectionWithOtherKeys()
    {
        var assets = Assets(("acme.yml", Acme));
        const string text = "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n  fontName: Times\n---\nBody\n";

        var result = TemplateFixer.Apply(text, includeUnsafe: true, source => TemplateFixer.Diagnose(source, "t.md", assets));

        await Assert.That(result.Text).IsEqualTo("---\nbrand: acme.yml\ntheme:\n  fontName: Times\n---\nBody\n");
    }

    [Test]
    public async Task MarginsCm_OverridingOneBrandMargin_IsOneWarningOnItsLine()
    {
        var template = DocumentTemplate.Parse(
            "---\nbrand: b.yml\npage:\n  marginsCm: [3, 3, 3, 3]\n---\nBody",
            Options(Assets(("b.yml", "page:\n  marginTopCm: 1\n"))));

        var warning = await Assert.That(template.Warnings).HasSingleItem();
        await Assert.That(warning.Line).IsEqualTo(4);
        await Assert.That(warning.Message).Contains("page.marginTopCm is 3 here and 1 in the brand", StringComparison.Ordinal);
    }

    [Test]
    public async Task TemplateFontStyles_AddToTheBrandsFamilyWithoutWarning()
    {
        var definition = Compile(
            "---\nbrand: b/brand.yml\nfonts:\n  Lato:\n    italic: fonts/Lato-Italic.ttf\n---\nBody",
            Assets(("b/brand.yml", "fonts:\n  Lato:\n    regular: ../fonts/Lato-Regular.ttf\n")));

        var lato = await Assert.That(definition.Fonts).HasSingleItem();
        await Assert.That(lato.Regular).IsEqualTo("fonts/Lato-Regular.ttf");
        await Assert.That(lato.Italic).IsEqualTo("fonts/Lato-Italic.ttf");
        await Assert.That(definition.Warnings).IsEmpty();
    }

    [Test]
    public async Task LockedBrand_FailsAnOverrideNamingTheKeyAndTheBrand()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: acme.yml\ntheme:\n  accentColor: \"#000000\"\n---\nBody",
            Options(Assets(("acme.yml", "locked: true\n" + Acme)))));

        await Assert.That(error.Line).IsEqualTo(4);
        await Assert.That(error.Message).Contains("theme.accentColor", StringComparison.Ordinal);
        await Assert.That(error.Message).Contains("'acme.yml' is locked", StringComparison.Ordinal);
    }

    [Test]
    public async Task LockedBrand_AllowsKeysTheBrandDoesntSet()
    {
        var template = DocumentTemplate.Parse(
            "---\nbrand: acme.yml\ntheme:\n  headerText: Quote\n---\nBody",
            Options(Assets(("acme.yml", "locked: true\n" + Acme))));

        await Assert.That(template.Warnings).IsEmpty();
    }

    [Test]
    [Arguments("data:\n  name: string\n", 1, "data")]
    [Arguments("theme:\n  fontSize: 10\ndocumentTitle: X\n", 3, "documentTitle")]
    [Arguments("checks:\n  - pages: { max: 1 }\n", 1, "checks")]
    [Arguments("brand: other.yml\n", 1, "brand")]
    public async Task ContentKeyInABrand_FailsNamingTheBrandFileAndLine(string brand, int line, string key)
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\ndocumentTitle: T\nbrand: acme.yml\n---\nBody",
            Options(Assets(("acme.yml", brand)))));

        await Assert.That(error.Line).IsEqualTo(3);
        await Assert.That(error.Message).Contains($"in brand file 'acme.yml' at line {line}: A brand file can't set '{key}'", StringComparison.Ordinal);
        await Assert.That(error.Message).Contains("page, fonts, theme, styles, culture, locked", StringComparison.Ordinal);

        // The diagnostic is on the template's brand line, without fixes: they would edit the wrong file.
        var diagnostic = await Assert.That(error.Diagnostics).HasSingleItem();
        await Assert.That((diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn)).IsEqualTo((3, 1, 3, 16));
        await Assert.That(diagnostic.Fixes).IsEmpty();
    }

    [Test]
    public async Task MisspelledKeyInABrand_HasNoFixOnTheTemplate()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: acme.yml\n---\ntheme",
            Options(Assets(("acme.yml", "theme:\n  fontSzie: 10\n")))));

        await Assert.That(error.Message).Contains("in brand file 'acme.yml' at line 2", StringComparison.Ordinal);
        await Assert.That((await Assert.That(error.Diagnostics).HasSingleItem()).Fixes).IsEmpty();
    }

    [Test]
    public async Task InvalidBrandValue_NamesTheBrandFileAndItsLine()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\ndocumentTitle: T\nbrand: acme.yml\n---\nBody",
            Options(Assets(("acme.yml", "theme:\n  accentColor: red\n")))));

        await Assert.That(error.Line).IsEqualTo(3);
        await Assert.That(await Assert.That(error.Errors).HasSingleItem()).Contains("(from brand file 'acme.yml' at line 2) (in 't.md' at line 3)", StringComparison.Ordinal);
        var diagnostic = await Assert.That(error.Diagnostics).HasSingleItem();
        await Assert.That((diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn)).IsEqualTo((3, 1, 3, 16));
        await Assert.That(diagnostic.Message).Contains("from brand file 'acme.yml' at line 2", StringComparison.Ordinal);
        await Assert.That(diagnostic.Fixes).IsEmpty();
    }

    [Test]
    public async Task MisspelledBrandFont_HasNoFixOnTheTemplate()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: acme.yml\n---\nHelvetic",
            Options(Assets(("acme.yml", "theme:\n  fontName: Helvetic\n")))));

        var diagnostic = await Assert.That(error.Diagnostics).HasSingleItem();
        await Assert.That(diagnostic.Line).IsEqualTo(2);
        await Assert.That(diagnostic.Fixes).IsEmpty();
    }

    [Test]
    public async Task ConformanceErrorOnABrandFont_IsOnTheBrandLine()
    {
        var template = DocumentTemplate.Parse(
            "---\ndocumentTitle: T\nbrand: acme.yml\n---\nBody",
            Options(Assets(("acme.yml", "theme:\n  fontName: Helvetica\n"))));

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        await Assert.That(error.Line).IsEqualTo(3);
        var message = await Assert.That(error.Errors).HasSingleItem();
        await Assert.That(message).Contains("(from brand file 'acme.yml' at line 2) (in 't.md' at line 3)", StringComparison.Ordinal);
        await Assert.That(TemplateErrorDiagnostics.LineOf(message)).IsEqualTo(3);
    }

    [Test]
    public async Task MissingBrand_FailsNamingThePath()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: brands/missing.yml\n---\nBody",
            Options(Assets())));

        await Assert.That(error.Line).IsEqualTo(2);
        await Assert.That(error.Message).Contains("brand 'brands/missing.yml' was not found", StringComparison.Ordinal);
    }

    [Test]
    public async Task EmptyBrand_Fails()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\nbrand:\n---\nBody", Options(Assets())));

        await Assert.That(error.Message).Contains("brand takes the path of a brand file", StringComparison.Ordinal);
    }

    [Test]
    public async Task BrandFile_MayHaveDocumentMarkersAByteOrderMarkAndCrLf()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("---\r\n# Acme\r\ntheme:\r\n  fontSize: 12\r\n...\r\n")).ToArray();
        var definition = Compile("---\nbrand: acme.yml\n---\nBody", new InMemoryAssetProvider([new("acme.yml", bytes)]));

        await Assert.That(definition.Theme!.FontSize).IsEqualTo(12);
    }

    [Test]
    public async Task BrandOutsideTheAssetRoot_IsNotRead()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "templates")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "outside.yml"), Acme);

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: ../outside.yml\n---\nBody",
            new TemplateOptions { Name = "t.md", Assets = new DirectoryAssetProvider(root) }));

        await Assert.That(error.Message).Contains("brand '../outside.yml' was not found", StringComparison.Ordinal);
    }

    [Test]
    public async Task BrandFontOutsideTheAssetRoot_IsNotRead()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(root, "brand.yml"), "fonts:\n  Lato:\n    regular: ../Lato-Regular.ttf\ntheme:\n  fontName: Lato\n");
        File.WriteAllBytes(Path.Combine(scope.Path, "Lato-Regular.ttf"), LatoRegular());

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: brand.yml\n---\nBody",
            new TemplateOptions { Name = "t.md", Assets = new DirectoryAssetProvider(root) }));

        await Assert.That(error.Message).Contains("'../Lato-Regular.ttf' was not found", StringComparison.Ordinal);
        await Assert.That(error.Message).Contains("from brand file 'brand.yml' at line 3", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("brand", "fonts/a.ttf", "brand/fonts/a.ttf")]
    [Arguments("..", "../fonts/a.ttf", "../../fonts/a.ttf")]
    [Arguments("../../brands", "../fonts/a.ttf", "../../fonts/a.ttf")]
    [Arguments("a/b", "./c/../d.ttf", "a/b/d.ttf")]
    [Arguments("a\\b", "c.ttf", "a/b/c.ttf")]
    [Arguments("", "fonts/a.ttf", "fonts/a.ttf")]
    [Arguments("brand", "/abs/a.ttf", "/abs/a.ttf")]
    public async Task FontPaths_AreRelativeToTheBrandFolder(string folder, string path, string expected)
    {
        await Assert.That(MarkdownTemplateParser.RelativeTo(folder, path)).IsEqualTo(expected);
    }

    [Test]
    public async Task TemplateWithoutBrand_HasNoBrandAndItsOwnLook()
    {
        var definition = Compile("---\ntheme:\n  fontSize: 9\n---\nBody", Assets());

        Assert.Null(definition.Brand);
        await Assert.That(await Assert.That(definition.Look).HasSingleItem()).IsEqualTo(new LookValue("theme.fontSize", "9", LookSource.Template, 3));
    }

    internal static byte[] LatoRegular() => File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf"));

    private static MarkdownTemplateDefinition Compile(string template, IAssetProvider assets) =>
        new MarkdownTemplateDocumentCompiler(template, "t.md", assets).Definition;

    private static TemplateOptions Options(IAssetProvider assets) => new() { Name = "t.md", Assets = assets };

    private static InMemoryAssetProvider Assets(params (string Name, object Content)[] assets) =>
        new(assets.Select(asset => new KeyValuePair<string, byte[]>(
            asset.Name,
            asset.Content as byte[] ?? Encoding.UTF8.GetBytes((string)asset.Content))));
}
