using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The heading font, the text and heading colours and the default heading alignment.</summary>
public sealed class ThemeLookTests
{
    private static IReadOnlyList<Letter> Letters(string template)
    {
        var bytes = DocumentTemplate.Parse(template).Render(new { });
        using var document = PdfDocument.Open(bytes);
        return [.. document.GetPage(1).Letters];
    }

    private static IEnumerable<Letter> Of(IReadOnlyList<Letter> letters, string word)
    {
        var text = string.Concat(letters.Select(letter => letter.Value));
        var start = text.IndexOf(word, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{word}' is not on the page: {text}");
        return letters.Skip(start).Take(word.Length);
    }

    private static (double R, double G, double B) Rgb(Letter letter)
    {
        var (r, g, b) = letter.Color.ToRGBValues();
        return (Math.Round(r, 2), Math.Round(g, 2), Math.Round(b, 2));
    }

    [Fact]
    public void HeadingFontName_SetsTheFontOfHeadingsOnly()
    {
        var letters = Letters("---\ntheme:\n  fontName: Helvetica\n  headingFontName: Times\n---\n# Title\n\nBody text\n");

        Assert.All(Of(letters, "Title"), letter => Assert.Contains("Times", letter.FontName, StringComparison.Ordinal));
        Assert.All(Of(letters, "Body"), letter => Assert.Contains("Helvetica", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void HeadingFontName_KeepsCodeInTheCodeFont()
    {
        var letters = Letters("---\ntheme:\n  headingFontName: Times\n---\n# Title `code`\n");

        Assert.All(Of(letters, "code"), letter => Assert.Contains("Courier", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void HeadingFontName_Unknown_FailsParsing()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("---\ntheme:\n  headingFontName: Nope\n---\n# Title\n"));

        Assert.Contains("theme.headingFontName 'Nope'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TextAndHeadingColor_ColourTheirText()
    {
        var letters = Letters("---\ntheme:\n  textColor: \"#336699\"\n  headingColor: \"#990000\"\n---\n# Title\n\nBody text\n\n- Item\n");

        Assert.All(Of(letters, "Title"), letter => Assert.Equal((0.6, 0.0, 0.0), Rgb(letter)));
        Assert.All(Of(letters, "Body"), letter => Assert.Equal((0.2, 0.4, 0.6), Rgb(letter)));
        Assert.All(Of(letters, "Item"), letter => Assert.Equal((0.2, 0.4, 0.6), Rgb(letter)));
    }

    [Fact]
    public void HeadingColor_DefaultsToTheTextColor()
    {
        var letters = Letters("---\ntheme:\n  textColor: \"#336699\"\n---\n# Title\n");

        Assert.All(Of(letters, "Title"), letter => Assert.Equal((0.2, 0.4, 0.6), Rgb(letter)));
    }

    [Theory]
    [InlineData("textColor")]
    [InlineData("headingColor")]
    public void Color_NotHex_FailsParsing(string key)
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse($"---\ntheme:\n  {key}: blue\n---\n# Title\n"));

        Assert.Contains($"theme.{key} must be in #RRGGBB format.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultHeadingAlignment_CentersHeadings_AndLeavesParagraphs()
    {
        var letters = Letters("---\ndefaults:\n  heading:\n    alignment: center\n---\n# Title\n\nBody\n");

        var title = Of(letters, "Title").ToArray();
        var body = Of(letters, "Body").First();
        var center = (title[0].StartBaseLine.X + title[^1].EndBaseLine.X) / 2;
        Assert.InRange(center, (595.28 / 2) - 2, (595.28 / 2) + 2);
        Assert.InRange(body.StartBaseLine.X, 0, 80);
    }

    [Fact]
    public void DefaultHeadingAlignment_Invalid_FailsParsing()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("---\ndefaults:\n  heading:\n    alignment: middle\n---\n# Title\n"));

        Assert.Contains("defaults.heading.alignment", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Brand_SetsTheNewKeys_AndTheTemplateOverridesThem()
    {
        var assets = new Templating.Assets.InMemoryAssetProvider(new Dictionary<string, byte[]>
        {
            ["brand.yml"] = "theme:\n  headingFontName: Times\n  textColor: \"#336699\"\ndefaults:\n  heading:\n    alignment: right\n"u8.ToArray(),
        });
        var template = DocumentTemplate.Parse(
            "---\nbrand: brand.yml\ntheme:\n  textColor: \"#990000\"\n---\n# Title\n",
            new TemplateOptions { Assets = assets });

        using var document = PdfDocument.Open(template.Render(new { }));
        var title = Of([.. document.GetPage(1).Letters], "Title").ToArray();
        Assert.All(title, letter =>
        {
            Assert.Contains("Times", letter.FontName, StringComparison.Ordinal);
            Assert.Equal((0.6, 0.0, 0.0), Rgb(letter));
        });
        Assert.True(title[0].StartBaseLine.X > 300, "The brand's heading alignment puts the title on the right.");
    }
}
