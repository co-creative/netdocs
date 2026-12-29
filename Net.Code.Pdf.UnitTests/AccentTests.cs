using System.Text;
using Net.Code.Pdf.Templating;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>A letter followed by its accent, as macOS writes names, prints as the one character it is.</summary>
public sealed class AccentTests
{
    private const string Lato = "fonts:\n  Lato:\n    regular: Lato.ttf\n";

    private const string Everything =
        "# Dear {{ name }}\n\n{{ name }}, *{{ name }}* and `{{ name }}`[^1]\n\n| Name |\n| --- |\n| {{ name }} |\n\n```\nname\t= {{ name }};\n```\n\n" +
        ":::image path=\"name.svg\" width=4\n:::\n\n[^1]: About {{ name }}.\n";

    private static readonly string Name = "Zo\u00EB Fran\u00E7ois \u00C5ngstr\u00F6m Mu\u00F1oz";

    [Test]
    [Arguments("theme:\n  headerText: \"{h1}\"\n")]
    [Arguments(Lato + "theme:\n  fontName: Lato\n  codeFontName: Lato\n  headerText: \"{h1}\"\n")]
    public async Task NameInParts_GivesTheSamePdf(string frontMatter)
    {
        var markdown = $"---\n{frontMatter}---\n{Everything}";
        var parts = Name.Normalize(NormalizationForm.FormD);
        await Assert.That(parts).IsNotEqualTo(Name);

        var whole = Parse(markdown, Name).Render(new { name = Name });
        var composed = Parse(markdown, parts).Render(new { name = parts });

        await Assert.That(composed.AsSpan().SequenceEqual(whole)).IsTrue();
        using var pdf = PdfDocument.Open(composed);
        await Assert.That(pdf.GetPage(1).Text).Contains("Zo\u00EB");
    }

    [Test]
    public async Task TwoAccents_AreOneCharacter()
    {
        // Vietnamese: e with a circumflex and an acute; the marks may come in either order when they don't touch.
        var markdown = "---\nfonts:\n  Plex:\n    regular: Plex.ttf\ntheme:\n  fontName: Plex\n---\n{{ name }}";

        var whole = Parse(markdown).Render(new { name = "\u1EBF \u1EC7" });

        await Assert.That(Parse(markdown).Render(new { name = "e\u0302\u0301 e\u0323\u0302" }).AsSpan().SequenceEqual(whole)).IsTrue();
        await Assert.That(Parse(markdown).Render(new { name = "\u00EA\u0301 e\u0302\u0323" }).AsSpan().SequenceEqual(whole)).IsTrue();
    }

    [Test]
    public async Task FontWithOnlyTheParts_KeepsThem()
    {
        var font = new SyntheticTrueTypeFont();
        font.Map('e');
        font.Map(0x0301);
        var template = "---\nfonts:\n  Test:\n    regular: test.ttf\ntheme:\n  fontName: Test\n  pageNumberText: \"\"\n---\ne\u0301";

        var parsed = DocumentTemplate.Parse(template, new TemplateOptions { Assets = Assets(("test.ttf", font.Build())) });
        var report = await parsed.LayoutAsync(new { });

        await Assert.That(report.Pages[0].Blocks[0].Runs.Single().Text).IsEqualTo("e\u0301");
        await Assert.That(parsed.Render(new { }).Length).IsGreaterThan(0);
    }

    [Test]
    public async Task FontWithNeither_TakesTheFallbackFont()
    {
        var font = new SyntheticTrueTypeFont();
        font.Map('e');
        var template = "---\nfonts:\n  Test:\n    regular: test.ttf\n  Lato:\n    regular: Lato.ttf\ntheme:\n  fontName: Test\n  fallbackFonts: [Lato]\n  pageNumberText: \"\"\n---\nee\u0301";

        var pdf = DocumentTemplate.Parse(template, new TemplateOptions { Assets = Assets(("test.ttf", font.Build())) }).Render(new { });

        using var document = PdfDocument.Open(pdf);
        var letters = document.GetPage(1).Letters;
        await Assert.That(letters.Select(letter => letter.Value)).IsEquivalentTo(["e", "\u00E9"], CollectionOrdering.Matching);
        await Assert.That(letters[1].FontName!).Contains("Lato");
    }

    [Test]
    public async Task AccentNoCharacterHas_IsStillAnError()
    {
        // There is no single character for q with a tilde.
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Parse("Dear {{ name }}").Render(new { name = "Zoe\u0308 q\u0303" }));

        await Assert.That(exception.Message).Contains("U+0303");
        await Assert.That(exception.Message).Contains("'name'");
    }

    [Test]
    public async Task LayoutReport_HasTheComposedTextWithItsPath()
    {
        var report = await Parse("Dear {{ name }} and {{ other }}").LayoutAsync(new { name = "Zoe\u0308", other = "Rene\u0301e" });

        var run = report.Pages[0].Blocks[0].Runs.Single();
        await Assert.That(run.Text).IsEqualTo("Dear Zo\u00EB and Ren\u00E9e");
        await Assert.That(run.Segments.Select(segment => $"{segment.DataPath}:{run.Text.Substring(segment.Offset, segment.Length)}"))
            .IsEquivalentTo(["name:Zo\u00EB", "other:Ren\u00E9e"], CollectionOrdering.Matching);
    }

    private static DocumentTemplate Parse(string markdown, string svgText = "x") => DocumentTemplate.Parse(
        markdown,
        new TemplateOptions
        {
            Assets = Assets(("name.svg", Encoding.UTF8.GetBytes(
                $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"200\" height=\"20\"><text x=\"0\" y=\"15\">{svgText}</text></svg>"))),
        });

    private static InMemoryAssetProvider Assets(params (string Name, byte[] Bytes)[] assets) => new(
    [
        new("Lato.ttf", File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("invoices", "fonts", "Lato-Regular.ttf"))),
        new("Plex.ttf", File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "IBMPlexSans", "IBMPlexSans-Regular.ttf"))),
        .. assets.Select(asset => new KeyValuePair<string, byte[]>(asset.Name, asset.Bytes)),
    ]);
}
