using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Text in SVG images (issue #4, openspec add-svg-text): <c>text</c> drawn as text in the template's fonts, in the
/// PDF and on the SVG pages.
/// </summary>
public sealed partial class SvgTextTests
{
    private const string Lato = "fonts:\n  Lato:\n    regular: Lato-Regular.ttf\n    bold: Lato-Bold.ttf\n";

    private static readonly string Fonts = Path.Combine(Path.GetDirectoryName(TemplateRenderingIntegrationTests.ExamplePath("x"))!, "fonts");

    private static InMemoryAssetProvider Assets(string svg, params string[] fonts)
    {
        var files = new Dictionary<string, byte[]> { ["chart.svg"] = Encoding.UTF8.GetBytes(svg) };
        foreach (var font in fonts.Append("Lato-Regular.ttf").Append("Lato-Bold.ttf"))
        {
            files[font] = File.ReadAllBytes(Path.Combine(Fonts, font.Replace('/', Path.DirectorySeparatorChar)));
        }

        return new InMemoryAssetProvider(files);
    }

    private static string Svg(string content, string attributes = "") =>
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"400\" height=\"200\" viewBox=\"0 0 400 200\"{attributes}>\n{content}\n</svg>";

    private static DocumentTemplate Template(string svg, string frontMatter = Lato + "theme:\n  fontName: Lato\n", params string[] fonts) =>
        DocumentTemplate.Parse($"---\n{frontMatter}---\n![A chart](chart.svg)\n", new TemplateOptions { Assets = Assets(svg, fonts) });

    private static byte[] Render(string svg, string frontMatter = Lato + "theme:\n  fontName: Lato\n", params string[] fonts) =>
        Template(svg, frontMatter, fonts).Render(new { });

    private static List<Letter> Letters(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return [.. document.GetPage(1).Letters];
    }

    private static Letter[] Word(IEnumerable<Letter> letters, string word)
    {
        var all = letters.ToArray();
        var text = string.Concat(all.Select(letter => letter.Value));
        var at = text.IndexOf(word, StringComparison.Ordinal);
        return at < 0 ? throw new InvalidOperationException($"'{word}' isn't in '{text}'") : all[at..(at + word.Length)];
    }

    [Test]
    public async Task ChartLabel_IsTextInTheDeclaredBoldFace()
    {
        var pdf = Render(Svg("<text x=\"200\" y=\"30\" font-weight=\"600\" text-anchor=\"middle\">2025</text>", " font-family=\"Lato, sans-serif\""));

        var label = Word(Letters(pdf), "2025");
        await Assert.That(label.All(letter => (letter.FontName ?? string.Empty).Contains("Lato-Bold", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task TextAnchor_PlacesTheStartTheMiddleOrTheEndAtX()
    {
        var pdf = Render(Svg(
            "<text x=\"200\" y=\"40\">ab</text><text x=\"200\" y=\"80\" text-anchor=\"middle\">cd</text><text x=\"200\" y=\"120\" text-anchor=\"end\">ef</text>"));

        var letters = Letters(pdf);
        var start = Word(letters, "ab");
        var middle = Word(letters, "cd");
        var end = Word(letters, "ef");
        var left = start[0].StartBaseLine.X;
        await Assert.That(Math.Abs(middle[^1].EndBaseLine.X + middle[0].StartBaseLine.X - (2 * left))).IsLessThan(0.5);
        await Assert.That(Math.Abs(end[^1].EndBaseLine.X - left)).IsLessThan(0.5);
    }

    [Test]
    public async Task UndeclaredFamily_UsesTheBodyFont()
    {
        var letters = Letters(Render(Svg("<text x=\"10\" y=\"40\" font-family=\"Arial\">Body</text>")));

        await Assert.That(Word(letters, "Body")[0].FontName).Contains("Lato-Regular", StringComparison.Ordinal);
    }

    [Test]
    public async Task FontSize_IsInheritedFromAGroup()
    {
        var letters = Letters(Render(Svg("<g font-size=\"40\"><text x=\"10\" y=\"60\">H</text></g><text x=\"10\" y=\"150\" font-size=\"10\">I</text>")));

        var big = Word(letters, "H")[0].BoundingBox.Height;
        var small = Word(letters, "I")[0].BoundingBox.Height;
        await Assert.That(big / small).IsBetween(3.5, 4.5);
    }

    [Test]
    public async Task EmOffsetAndCollapsedWhitespace_PlaceTheTextAsABrowserDoes()
    {
        var letters = Letters(Render(Svg(
            "<text x=\"10\" y=\"50\" dy=\"1em\" font-size=\"20\">\n   one\n   two  </text><text x=\"200\" y=\"70\" font-size=\"20\">three</text>")));

        var text = string.Concat(letters.Select(letter => letter.Value));
        await Assert.That(text).Contains("one two", StringComparison.Ordinal);
        await Assert.That(Math.Abs(Word(letters, "one")[0].StartBaseLine.Y - Word(letters, "three")[0].StartBaseLine.Y)).IsLessThan(0.01);
    }

    [Test]
    public async Task DominantBaselineMiddle_MovesTheTextDown()
    {
        var letters = Letters(Render(Svg("<text x=\"10\" y=\"50\">auto</text><text x=\"200\" y=\"50\" dominant-baseline=\"middle\">mid</text>")));

        // PDF y grows upwards: a text moved down in the SVG has a lower baseline.
        await Assert.That(Word(letters, "mid")[0].StartBaseLine.Y).IsLessThan(Word(letters, "auto")[0].StartBaseLine.Y - 1);
    }

    [Test]
    public async Task RotatedLabel_IsWrittenRotated()
    {
        var letters = Letters(Render(Svg("<g transform=\"rotate(-90 20 100)\"><text x=\"20\" y=\"100\">axis</text></g>")));

        var axis = Word(letters, "axis");
        await Assert.That(Math.Abs(axis[^1].StartBaseLine.X - axis[0].StartBaseLine.X)).IsLessThan(0.5);
        await Assert.That(axis[^1].StartBaseLine.Y).IsGreaterThan(axis[0].StartBaseLine.Y);
    }

    [Test]
    public async Task TextInAnOpacityGroupWithAStroke_Renders()
    {
        var pdf = Render(Svg("<text x=\"10\" y=\"50\" font-size=\"30\" opacity=\"0.5\" stroke=\"red\" fill=\"blue\">Faded</text>"));

        await Assert.That(string.Concat(Letters(pdf).Select(letter => letter.Value))).Contains("Faded", StringComparison.Ordinal);
        // One opacity over fill and stroke is a transparency group: a second form.
        await Assert.That(Regex.Count(Encoding.Latin1.GetString(pdf), "/Subtype /Form")).IsEqualTo(2);
    }

    [Test]
    public async Task SameSvgTwice_IsOneFormWithItsText()
    {
        var assets = Assets(Svg("<text x=\"10\" y=\"50\">Twice</text>"));
        var template = DocumentTemplate.Parse($"---\n{Lato}theme:\n  fontName: Lato\n---\n![a](chart.svg)\n\n![b](chart.svg)\n", new TemplateOptions { Assets = assets });

        var pdf = template.Render(new { });

        var text = string.Concat(Letters(pdf).Select(letter => letter.Value));
        await Assert.That(Regex.Count(text, "Twice")).IsEqualTo(2);
        await Assert.That(Regex.Count(Encoding.Latin1.GetString(pdf), "/Subtype /Form")).IsEqualTo(1);
    }

    [Test]
    public async Task FallbackFont_TakesTheCharactersTheFontLacks()
    {
        const string frontMatter = "fonts:\n  Fraunces:\n    regular: Fraunces/Fraunces9pt-Regular.ttf\n  IBM Plex Sans:\n    regular: IBMPlexSans/IBMPlexSans-Regular.ttf\n" +
            "theme:\n  fontName: Fraunces\n  fallbackFonts: [IBM Plex Sans]\n";

        var letters = Letters(Render(Svg("<text x=\"10\" y=\"50\">CO\u2082</text>"), frontMatter, "Fraunces/Fraunces9pt-Regular.ttf", "IBMPlexSans/IBMPlexSans-Regular.ttf"));

        await Assert.That(Word(letters, "CO\u2082")[0].FontName).Contains("Fraunces", StringComparison.Ordinal);
        await Assert.That(Word(letters, "CO\u2082")[2].FontName).Contains("IBMPlexSans", StringComparison.Ordinal);
    }

    [Test]
    public async Task CharacterNoFontHas_FailsNamingTheTextAndItsLine()
    {
        var template = Template(Svg("<rect width=\"1\" height=\"1\"/>\n<text x=\"10\" y=\"50\">\u4e2d</text>"));

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }));

        await Assert.That(exception.Message).Contains("<text>\u4e2d</text>", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("has no glyph", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("line 3 of the SVG", StringComparison.Ordinal);
    }

    [Test]
    public async Task Validation_AcceptsText()
    {
        var result = Template(Svg("<text x=\"10\" y=\"50\">Label</text>")).Validate([new { }]);

        await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task GradientOnText_FailsValidation()
    {
        var svg = Svg("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/></linearGradient></defs><text x=\"1\" y=\"9\" fill=\"url(#g)\">Hi</text>");

        var result = Template(svg).Validate([new { }]);

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Errors[0]).Contains("a gradient on <text>", StringComparison.Ordinal);
    }

    [Test]
    public async Task SvgPage_WritesTheTextWithItsOwnFont()
    {
        var pages = await Template(Svg("<text x=\"200\" y=\"30\" text-anchor=\"middle\">Label</text>"))
            .RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var image = ImageData().Match(pages[0]);
        await Assert.That(image.Success).IsTrue();
        var inner = Encoding.UTF8.GetString(Convert.FromBase64String(image.Groups[1].Value));
        await Assert.That(inner).Contains("@font-face", StringComparison.Ordinal);
        await Assert.That(inner).Contains(">Label</tspan>", StringComparison.Ordinal);
        await Assert.That(inner).Contains("textLength=", StringComparison.Ordinal);
    }

    [Test]
    public async Task Tspans_ContinueTheTextOrStartANewLine()
    {
        var letters = Letters(Render(Svg(
            "<text x=\"20\" y=\"40\" font-size=\"20\">one\n  <tspan font-weight=\"bold\" fill=\"red\">two</tspan>\n  <tspan x=\"20\" dy=\"1.5em\">three</tspan>\n</text>" +
            "<text x=\"20\" y=\"70\" font-size=\"20\">four</text>")));

        await Assert.That(string.Concat(letters.Select(letter => letter.Value))).Contains("one two", StringComparison.Ordinal);
        await Assert.That(Word(letters, "two")[0].StartBaseLine.Y).IsEqualTo(Word(letters, "one")[0].StartBaseLine.Y).Within(0.01);
        await Assert.That(Word(letters, "two")[0].FontName).Contains("Bold", StringComparison.Ordinal);
        await Assert.That(Word(letters, "three")[0].StartBaseLine.X).IsEqualTo(Word(letters, "one")[0].StartBaseLine.X).Within(0.01);
        await Assert.That(Word(letters, "three")[0].StartBaseLine.Y).IsEqualTo(Word(letters, "four")[0].StartBaseLine.Y).Within(0.01);
    }

    [Test]
    public async Task TextAnchor_CentresEachLineOfTspans()
    {
        var letters = Letters(Render(Svg(
            "<text text-anchor=\"middle\"><tspan x=\"200\" y=\"40\">wide line</tspan> <tspan x=\"200\" y=\"70\">ab</tspan></text>")));

        double Middle(string word) => (Word(letters, word)[0].StartBaseLine.X + Word(letters, word)[^1].EndBaseLine.X) / 2;
        await Assert.That(Middle("wide line")).IsEqualTo(Middle("ab")).Within(0.1);
    }

    [Test]
    public async Task SvgPage_KeepsATspansColour()
    {
        var pages = await Template(Svg("<text x=\"10\" y=\"30\">A <tspan fill=\"#ff0000\">red</tspan></text>"))
            .RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var inner = Encoding.UTF8.GetString(Convert.FromBase64String(ImageData().Match(pages[0]).Groups[1].Value));
        await Assert.That(inner).Matches("fill=\"#ff0000\"[^>]*>red</tspan>");
    }

    [Test]
    public async Task Rendering_IsDeterministic()
    {
        var svg = Svg("<text x=\"200\" y=\"30\" text-anchor=\"middle\" font-weight=\"bold\">Same</text>");

        await Assert.That(Render(svg)).IsEquivalentTo(Render(svg), CollectionOrdering.Matching);
    }

    [GeneratedRegex("data:image/svg\\+xml;base64,([A-Za-z0-9+/=]+)")]
    private static partial Regex ImageData();
}
