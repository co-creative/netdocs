using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The <c>styles</c> section: the look of each Markdown element, and <c>theme.textColor</c> under it.</summary>
public sealed class ElementStyleTests
{
    private static IReadOnlyList<Letter> Letters(string template, RenderSettings? settings = null)
    {
        var bytes = DocumentTemplate.Parse(template).Render(new { }, settings);
        using var document = PdfDocument.Open(bytes);
        return [.. document.GetPage(1).Letters];
    }

    private static Letter[] Of(IReadOnlyList<Letter> letters, string word)
    {
        var text = string.Concat(letters.Select(letter => letter.Value));
        var start = text.IndexOf(word, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{word}' is not on the page: {text}");
        return [.. letters.Skip(start).Take(word.Length)];
    }

    private static (double R, double G, double B) Rgb(Letter letter)
    {
        var (r, g, b) = letter.Color.ToRGBValues();
        return (Math.Round(r, 2), Math.Round(g, 2), Math.Round(b, 2));
    }

    private static double Size(IReadOnlyList<Letter> letters, string word) => Math.Round(Of(letters, word)[0].PointSize, 1);

    private static DocumentTemplateException ParseFails(string frontMatter) =>
        Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse($"---\n{frontMatter}---\n# Title\n"));

    [Fact]
    public void WithoutStyles_HeadingsHaveTheBuiltInSizes_ToLevelFive()
    {
        var letters = Letters("# One\n\n## Two\n\n### Three\n\n#### Four\n\n##### Five\n\nBody\n");

        Assert.Equal([18, 14, 12, 11, 10, 10], new[] { "One", "Two", "Three", "Four", "Five", "Body" }.Select(word => Size(letters, word)));
        Assert.All(Of(letters, "Five"), letter => Assert.Contains("Bold", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void HeadingLevelSix_FailsValidation()
    {
        var exception = Assert.Throws<DocumentTemplateException>(() => DocumentTemplate.Parse("###### Six\n"));

        Assert.Contains("level must be between 1 and 5", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LevelStyle_OverridesHeading_KeyByKey()
    {
        const string Template = """
            ---
            styles:
              heading:
                color: "#990000"
                fontName: Times
              h1:
                fontSize: 26
              h2: { fontSize: 9, color: "#336699", bold: false, italic: true }
            ---
            # Title

            ## Sub

            Body
            """;

        var letters = Letters(Template);

        Assert.Equal(26, Size(letters, "Title"));
        Assert.All(Of(letters, "Title"), letter =>
        {
            Assert.Equal((0.6, 0.0, 0.0), Rgb(letter));
            Assert.Contains("Times-Bold", letter.FontName, StringComparison.Ordinal);
        });
        Assert.Equal(9, Size(letters, "Sub"));
        Assert.All(Of(letters, "Sub"), letter =>
        {
            Assert.Equal((0.2, 0.4, 0.6), Rgb(letter));
            Assert.Contains("Times-Italic", letter.FontName, StringComparison.Ordinal);
        });
        Assert.All(Of(letters, "Body"), letter => Assert.Contains("Helvetica", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void StyledHeading_StaysAHeadingInATaggedPdf()
    {
        var bytes = DocumentTemplate.Parse("---\nstyles:\n  h1: { fontSize: 30 }\n---\n# Title\n\n#### Four\n").Render(new { }, new RenderSettings { Tagged = true });

        var text = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Contains("/S /H1", text, StringComparison.Ordinal);
        Assert.Contains("/S /H4", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HeadingCode_StaysInTheCodeFont()
    {
        var letters = Letters("---\nstyles:\n  heading:\n    fontName: Times\n---\n# Title `code`\n");

        Assert.All(Of(letters, "code"), letter => Assert.Contains("Courier", letter.FontName, StringComparison.Ordinal));
    }

    [Fact]
    public void Paragraph_TakesItsStyle_AndTheThemeTextColourBelowIt()
    {
        var letters = Letters("---\ntheme:\n  textColor: \"#336699\"\nstyles:\n  paragraph: { fontSize: 12, italic: true }\n---\n# Title\n\nBody\n");

        Assert.Equal(12, Size(letters, "Body"));
        Assert.All(Of(letters, "Body"), letter =>
        {
            Assert.Equal((0.2, 0.4, 0.6), Rgb(letter));
            Assert.Contains("Oblique", letter.FontName, StringComparison.Ordinal);
        });
        Assert.All(Of(letters, "Title"), letter => Assert.Equal((0.2, 0.4, 0.6), Rgb(letter)));
    }

    [Fact]
    public void ParagraphDirective_OverridesTheStyle()
    {
        var letters = Letters("---\nstyles:\n  paragraph: { fontSize: 12 }\n---\nIntro\n\n:::paragraph fontSize=8\nSmall\n:::\n");

        Assert.Equal(12, Size(letters, "Intro"));
        Assert.Equal(8, Size(letters, "Small"));
    }

    [Fact]
    public void ListAndQuote_StyleTheirParagraphs_InnermostLast()
    {
        const string Template = """
            ---
            styles:
              quote: { italic: true, color: "#990000" }
              list: { color: "#555555", fontSize: 9 }
            ---
            Plain

            > Quoted
            >
            > - Listed

            - Item
            """;

        var letters = Letters(Template);

        Assert.All(Of(letters, "Plain"), letter => Assert.Equal((0.0, 0.0, 0.0), Rgb(letter)));
        Assert.All(Of(letters, "Quoted"), letter =>
        {
            Assert.Equal((0.6, 0.0, 0.0), Rgb(letter));
            Assert.Contains("Oblique", letter.FontName, StringComparison.Ordinal);
        });
        Assert.All(Of(letters, "Listed"), letter =>
        {
            Assert.Equal((0.33, 0.33, 0.33), Rgb(letter));
            Assert.Contains("Oblique", letter.FontName, StringComparison.Ordinal);
        });
        Assert.Equal(9, Size(letters, "Item"));
        var marker = letters.First(letter => letter.Value == "\u2022");
        Assert.Equal((0.33, 0.33, 0.33), Rgb(marker));
        Assert.Equal(9, Math.Round(marker.PointSize, 1));
    }

    [Fact]
    public void Code_TakesItsStyle()
    {
        var letters = Letters("---\nstyles:\n  code: { fontSize: 8, color: \"#336699\", fontName: Times }\n---\nIntro\n\n```\nprint\n```\n");

        Assert.Equal(8, Size(letters, "print"));
        Assert.All(Of(letters, "print"), letter =>
        {
            Assert.Equal((0.2, 0.4, 0.6), Rgb(letter));
            Assert.Contains("Times", letter.FontName, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void TableHeaderAndBody_TakeTheirStyles()
    {
        const string Template = """
            ---
            styles:
              table:
                header: { fontSize: 11, color: "#000000", background: "#EEEEEE", bold: false }
                body: { fontSize: 8, color: "#336699" }
            ---
            | Name | Amount |
            |---|--:|
            | Pen | 3 |
            """;

        var bytes = DocumentTemplate.Parse(Template).Render(new { });
        using var document = PdfDocument.Open(bytes);
        var letters = document.GetPage(1).Letters;

        Assert.Equal(11, Size(letters, "Name"));
        Assert.All(Of(letters, "Name"), letter =>
        {
            Assert.Equal((0.0, 0.0, 0.0), Rgb(letter));
            Assert.DoesNotContain("Bold", letter.FontName, StringComparison.Ordinal);
        });
        Assert.Equal(8, Size(letters, "Pen"));
        Assert.All(Of(letters, "Pen"), letter => Assert.Equal((0.2, 0.4, 0.6), Rgb(letter)));
        var content = System.Text.Encoding.Latin1.GetString(document.GetPage(1).Operations
            .Select(operation => operation.ToString()).SelectMany(text => System.Text.Encoding.Latin1.GetBytes(text + "\n")).ToArray());
        Assert.Contains("93333", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Spacing_MovesTheNextBlockDown()
    {
        var plain = Letters("# Title\n\nBody\n");
        var spaced = Letters("---\nstyles:\n  h1: { spaceAfter: 2 }\n---\n# Title\n\nBody\n");

        var gap = Of(plain, "Body")[0].StartBaseLine.Y - Of(spaced, "Body")[0].StartBaseLine.Y;
        Assert.InRange(gap, (2 - 0.25) * 72 / 2.54 - 0.5, (2 - 0.25) * 72 / 2.54 + 0.5);
    }

    [Fact]
    public void HeadingAlignment_CentersHeadings_AndLeavesParagraphs()
    {
        var letters = Letters("---\nstyles:\n  heading:\n    alignment: center\n---\n# Title\n\nBody\n");

        var title = Of(letters, "Title");
        var center = (title[0].StartBaseLine.X + title[^1].EndBaseLine.X) / 2;
        Assert.InRange(center, (595.28 / 2) - 2, (595.28 / 2) + 2);
        Assert.InRange(Of(letters, "Body")[0].StartBaseLine.X, 0, 80);
    }

    [Fact]
    public void Brand_SetsStyles_AndTheTemplateOverridesThemPropertyByProperty()
    {
        var assets = new Templating.Assets.InMemoryAssetProvider(new Dictionary<string, byte[]>
        {
            ["brand.yml"] = "styles:\n  h1: { fontSize: 24, color: \"#336699\" }\n  heading:\n    alignment: right\n"u8.ToArray(),
        });
        var template = DocumentTemplate.Parse("---\nbrand: brand.yml\nstyles:\n  h1:\n    fontSize: 20\n---\n# Title\n", new TemplateOptions { Assets = assets });

        using var document = PdfDocument.Open(template.Render(new { }));
        var title = Of([.. document.GetPage(1).Letters], "Title");
        Assert.Equal(20, Math.Round(title[0].PointSize, 1));
        Assert.All(title, letter => Assert.Equal((0.2, 0.4, 0.6), Rgb(letter)));
        Assert.True(title[0].StartBaseLine.X > 300, "The brand's heading alignment puts the title on the right.");
    }

    [Theory]
    [InlineData("theme:\n  headingColor: \"#000000\"\n", "theme.headingColor moved to styles.heading.color")]
    [InlineData("theme:\n  headingFontName: Times\n", "theme.headingFontName moved to styles.heading.fontName")]
    [InlineData("defaults:\n  paragraph:\n    alignment: left\n", "styles.paragraph.alignment")]
    [InlineData("styles:\n  h6:\n    fontSize: 9\n", "Unsupported front matter section 'styles.h6'")]
    [InlineData("styles:\n  code:\n    bold: true\n", "styles.code doesn't take 'bold'")]
    [InlineData("styles:\n  table:\n    body:\n      background: \"#EEEEEE\"\n", "styles.table.body doesn't take 'background'")]
    [InlineData("styles:\n  h1: { size: 9 }\n", "styles.h1 doesn't take 'size'")]
    [InlineData("styles:\n  h1:\n    bold: maybe\n", "styles.h1.bold takes 'true' or 'false'")]
    [InlineData("styles:\n  h1:\n    fontSize: 0\n", "styles.h1.fontSize must be greater than zero")]
    [InlineData("styles:\n  h1:\n    color: red\n", "styles.h1.color must be in #RRGGBB format")]
    [InlineData("styles:\n  quote:\n    alignment: middle\n", "styles.quote.alignment")]
    [InlineData("styles:\n  paragraph:\n    spaceAfter: -1\n", "styles.paragraph.spaceAfter can't be negative")]
    [InlineData("styles:\n  h1:\n    fontName: Nope\n", "styles.h1.fontName 'Nope'")]
    public void InvalidStyle_FailsParsing(string frontMatter, string message)
    {
        var exception = ParseFails(frontMatter);

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidStyle_IsReportedAtItsLine()
    {
        var exception = ParseFails("styles:\n  h1: { fontSize: 9 }\n  h2:\n    color: red\n");

        Assert.Equal(5, exception.Line);
    }

    [Fact]
    public void StandardStyleFont_WithTextOutsideWinAnsi_FailsNamingTheStyle()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("---\nstyles:\n  h2:\n    fontName: Times\n---\n## \u0141\u00f3d\u017a\n").Render(new { }));

        Assert.Contains("styles.h2.fontName", exception.Message, StringComparison.Ordinal);
    }
}
