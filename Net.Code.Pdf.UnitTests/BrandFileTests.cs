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

    [Fact]
    public void BrandWithFonts_EmbedsTheFontRelativeToTheBrandFile()
    {
        var assets = Assets(
            ("brand/acme.yml", "fonts:\n  Lato:\n    regular: fonts/Lato-Regular.ttf\ntheme:\n  fontName: Lato\n"),
            ("brand/fonts/Lato-Regular.ttf", LatoRegular()));

        var template = DocumentTemplate.Parse("---\nbrand: brand/acme.yml\n---\nHello", Options(assets));

        using var pdf = PdfDocument.Open(template.Render(new { }));
        var letters = pdf.GetPage(1).Letters.Where(letter => !string.IsNullOrWhiteSpace(letter.Value)).ToList();
        Assert.Equal("Hello1/1", string.Concat(letters.Select(letter => letter.Value)));
        Assert.All(letters, letter => Assert.Contains("Lato", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void BrandValues_RenderAsTheSameValuesInTheTemplate()
    {
        const string body = "# Heading\n\nSee [the site](https://example.com).\n";
        var branded = DocumentTemplate.Parse($"---\nbrand: acme.yml\n---\n{body}", Options(Assets(("acme.yml", Acme))));
        var inline = DocumentTemplate.Parse($"---\n{Acme}\n---\n{body}", Options(Assets()));

        Assert.Equal(inline.Render(new { }), branded.Render(new { }));
        Assert.Empty(branded.Warnings);
    }

    [Fact]
    public void BrandValues_ApplyAndRecordTheirSource()
    {
        var definition = Compile("---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n---\nBody", Assets(("acme.yml", Acme)));

        Assert.Equal("#C8102E", definition.Theme!.AccentColor);
        Assert.Equal(11, definition.Theme.FontSize);
        Assert.Equal("Acme", definition.Theme.FooterText);
        Assert.Equal(2, definition.Page!.MarginLeftCm);
        Assert.Equal(new TemplateBrand("acme.yml", 2, false, definition.Brand!.KeyLines), definition.Brand);

        var effective = EffectiveLook.Of(definition).ToDictionary(value => value.Key);
        Assert.Equal(("11", LookSource.Template, 4), (effective["theme.fontSize"].Value, effective["theme.fontSize"].Source, effective["theme.fontSize"].Line));
        Assert.Equal(("#C8102E", LookSource.Brand, 6), (effective["theme.accentColor"].Value, effective["theme.accentColor"].Source, effective["theme.accentColor"].Line));
        Assert.Equal(("Helvetica", LookSource.Default), (effective["theme.fontName"].Value, effective["theme.fontName"].Source));
        Assert.Equal("brand acme.yml", EffectiveLook.Describe(effective["theme.accentColor"], definition.Brand));
    }

    [Fact]
    public void Override_IsWarnedWithBothValuesAndAnUnsafeFix()
    {
        var template = DocumentTemplate.Parse(
            "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n---\nBody",
            Options(Assets(("acme.yml", Acme))));

        var warning = Assert.Single(template.Warnings);
        Assert.Equal("BRAND_OVERRIDE", warning.Code);
        Assert.Equal((4, 3, 4, 15), (warning.Line, warning.Column, warning.EndLine, warning.EndColumn));
        Assert.Contains("theme.fontSize is 11 here and 10 in the brand (line 5)", warning.Message, StringComparison.Ordinal);
        Assert.Contains("'acme.yml'", warning.Message, StringComparison.Ordinal);
        var fix = Assert.Single(warning.Fixes);
        Assert.False(fix.Safe);
    }

    [Fact]
    public void OverrideFix_RemovesTheKeyAndItsEmptySection_AndTheTemplateStillParses()
    {
        var assets = Assets(("acme.yml", Acme));
        const string text = "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\nculture: nl-BE\n---\nBody\n";

        var result = TemplateFixer.Apply(text, includeUnsafe: true, source => TemplateFixer.Diagnose(source, "t.md", assets));

        Assert.Equal("---\nbrand: acme.yml\nculture: nl-BE\n---\nBody\n", result.Text);
        Assert.Empty(DocumentTemplate.Parse(result.Text, Options(assets)).Warnings);
    }

    [Fact]
    public void OverrideFix_KeepsASectionWithOtherKeys()
    {
        var assets = Assets(("acme.yml", Acme));
        const string text = "---\nbrand: acme.yml\ntheme:\n  fontSize: 11\n  fontName: Times\n---\nBody\n";

        var result = TemplateFixer.Apply(text, includeUnsafe: true, source => TemplateFixer.Diagnose(source, "t.md", assets));

        Assert.Equal("---\nbrand: acme.yml\ntheme:\n  fontName: Times\n---\nBody\n", result.Text);
    }

    [Fact]
    public void MarginsCm_OverridingOneBrandMargin_IsOneWarningOnItsLine()
    {
        var template = DocumentTemplate.Parse(
            "---\nbrand: b.yml\npage:\n  marginsCm: [3, 3, 3, 3]\n---\nBody",
            Options(Assets(("b.yml", "page:\n  marginTopCm: 1\n"))));

        var warning = Assert.Single(template.Warnings);
        Assert.Equal(4, warning.Line);
        Assert.Contains("page.marginTopCm is 3 here and 1 in the brand", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TemplateFontStyles_AddToTheBrandsFamilyWithoutWarning()
    {
        var definition = Compile(
            "---\nbrand: b/brand.yml\nfonts:\n  Lato:\n    italic: fonts/Lato-Italic.ttf\n---\nBody",
            Assets(("b/brand.yml", "fonts:\n  Lato:\n    regular: ../fonts/Lato-Regular.ttf\n")));

        var lato = Assert.Single(definition.Fonts);
        Assert.Equal("fonts/Lato-Regular.ttf", lato.Regular);
        Assert.Equal("fonts/Lato-Italic.ttf", lato.Italic);
        Assert.Empty(definition.Warnings);
    }

    [Fact]
    public void LockedBrand_FailsAnOverrideNamingTheKeyAndTheBrand()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: acme.yml\ntheme:\n  accentColor: \"#000000\"\n---\nBody",
            Options(Assets(("acme.yml", "locked: true\n" + Acme)))));

        Assert.Equal(4, error.Line);
        Assert.Contains("theme.accentColor", error.Message, StringComparison.Ordinal);
        Assert.Contains("'acme.yml' is locked", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LockedBrand_AllowsKeysTheBrandDoesntSet()
    {
        var template = DocumentTemplate.Parse(
            "---\nbrand: acme.yml\ntheme:\n  headerText: Quote\n---\nBody",
            Options(Assets(("acme.yml", "locked: true\n" + Acme))));

        Assert.Empty(template.Warnings);
    }

    [Theory]
    [InlineData("data:\n  name: string\n", 1, "data")]
    [InlineData("theme:\n  fontSize: 10\ndocumentTitle: X\n", 3, "documentTitle")]
    [InlineData("checks:\n  - pages: { max: 1 }\n", 1, "checks")]
    [InlineData("brand: other.yml\n", 1, "brand")]
    public void ContentKeyInABrand_FailsNamingTheBrandFileAndLine(string brand, int line, string key)
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\ndocumentTitle: T\nbrand: acme.yml\n---\nBody",
            Options(Assets(("acme.yml", brand)))));

        Assert.Equal(3, error.Line);
        Assert.Contains($"in brand file 'acme.yml' at line {line}: A brand file can't set '{key}'", error.Message, StringComparison.Ordinal);
        Assert.Contains("page, fonts, theme, defaults, culture, locked", error.Message, StringComparison.Ordinal);

        // The diagnostic is on the template's brand line, without fixes: they would edit the wrong file.
        var diagnostic = Assert.Single(error.Diagnostics);
        Assert.Equal((3, 1, 3, 16), (diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn));
        Assert.Empty(diagnostic.Fixes);
    }

    [Fact]
    public void MisspelledKeyInABrand_HasNoFixOnTheTemplate()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: acme.yml\n---\ntheme",
            Options(Assets(("acme.yml", "theme:\n  fontSzie: 10\n")))));

        Assert.Contains("in brand file 'acme.yml' at line 2", error.Message, StringComparison.Ordinal);
        Assert.Empty(Assert.Single(error.Diagnostics).Fixes);
    }

    [Fact]
    public void InvalidBrandValue_NamesTheBrandFileAndItsLine()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\ndocumentTitle: T\nbrand: acme.yml\n---\nBody",
            Options(Assets(("acme.yml", "theme:\n  accentColor: red\n")))));

        Assert.Equal(3, error.Line);
        Assert.Contains("(from brand file 'acme.yml' at line 2) (in 't.md' at line 3)", Assert.Single(error.Errors), StringComparison.Ordinal);
        var diagnostic = Assert.Single(error.Diagnostics);
        Assert.Equal((3, 1, 3, 16), (diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn));
        Assert.Contains("from brand file 'acme.yml' at line 2", diagnostic.Message, StringComparison.Ordinal);
        Assert.Empty(diagnostic.Fixes);
    }

    [Fact]
    public void MisspelledBrandFont_HasNoFixOnTheTemplate()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: acme.yml\n---\nHelvetic",
            Options(Assets(("acme.yml", "theme:\n  fontName: Helvetic\n")))));

        var diagnostic = Assert.Single(error.Diagnostics);
        Assert.Equal(2, diagnostic.Line);
        Assert.Empty(diagnostic.Fixes);
    }

    [Fact]
    public void ConformanceErrorOnABrandFont_IsOnTheBrandLine()
    {
        var template = DocumentTemplate.Parse(
            "---\ndocumentTitle: T\nbrand: acme.yml\n---\nBody",
            Options(Assets(("acme.yml", "theme:\n  fontName: Helvetica\n"))));

        var error = Assert.Throws<DocumentTemplateException>(() => template.Render(new { }, new RenderSettings { Conformance = PdfConformance.PdfA2B }));

        Assert.Equal(3, error.Line);
        var message = Assert.Single(error.Errors);
        Assert.Contains("(from brand file 'acme.yml' at line 2) (in 't.md' at line 3)", message, StringComparison.Ordinal);
        Assert.Equal(3, TemplateErrorDiagnostics.LineOf(message));
    }

    [Fact]
    public void MissingBrand_FailsNamingThePath()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: brands/missing.yml\n---\nBody",
            Options(Assets())));

        Assert.Equal(2, error.Line);
        Assert.Contains("brand 'brands/missing.yml' was not found", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyBrand_Fails()
    {
        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("---\nbrand:\n---\nBody", Options(Assets())));

        Assert.Contains("brand takes the path of a brand file", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BrandFile_MayHaveDocumentMarkersAByteOrderMarkAndCrLf()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("---\r\n# Acme\r\ntheme:\r\n  fontSize: 12\r\n...\r\n")).ToArray();
        var definition = Compile("---\nbrand: acme.yml\n---\nBody", new InMemoryAssetProvider([new("acme.yml", bytes)]));

        Assert.Equal(12, definition.Theme!.FontSize);
    }

    [Fact]
    public void BrandOutsideTheAssetRoot_IsNotRead()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "templates")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "outside.yml"), Acme);

        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: ../outside.yml\n---\nBody",
            new TemplateOptions { Name = "t.md", Assets = new DirectoryAssetProvider(root) }));

        Assert.Contains("brand '../outside.yml' was not found", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BrandFontOutsideTheAssetRoot_IsNotRead()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(root, "brand.yml"), "fonts:\n  Lato:\n    regular: ../Lato-Regular.ttf\ntheme:\n  fontName: Lato\n");
        File.WriteAllBytes(Path.Combine(scope.Path, "Lato-Regular.ttf"), LatoRegular());

        var error = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse(
            "---\nbrand: brand.yml\n---\nBody",
            new TemplateOptions { Name = "t.md", Assets = new DirectoryAssetProvider(root) }));

        Assert.Contains("'../Lato-Regular.ttf' was not found", error.Message, StringComparison.Ordinal);
        Assert.Contains("from brand file 'brand.yml' at line 3", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("brand", "fonts/a.ttf", "brand/fonts/a.ttf")]
    [InlineData("..", "../fonts/a.ttf", "../../fonts/a.ttf")]
    [InlineData("../../brands", "../fonts/a.ttf", "../../fonts/a.ttf")]
    [InlineData("a/b", "./c/../d.ttf", "a/b/d.ttf")]
    [InlineData("a\\b", "c.ttf", "a/b/c.ttf")]
    [InlineData("", "fonts/a.ttf", "fonts/a.ttf")]
    [InlineData("brand", "/abs/a.ttf", "/abs/a.ttf")]
    public void FontPaths_AreRelativeToTheBrandFolder(string folder, string path, string expected)
    {
        Assert.Equal(expected, MarkdownTemplateParser.RelativeTo(folder, path));
    }

    [Fact]
    public void TemplateWithoutBrand_HasNoBrandAndItsOwnLook()
    {
        var definition = Compile("---\ntheme:\n  fontSize: 9\n---\nBody", Assets());

        Assert.Null(definition.Brand);
        Assert.Equal(new LookValue("theme.fontSize", "9", LookSource.Template, 3), Assert.Single(definition.Look));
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
