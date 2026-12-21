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

    private static async Task<Letter[]> Of(IReadOnlyList<Letter> letters, string word)
    {
        var text = string.Concat(letters.Select(letter => letter.Value));
        var start = text.IndexOf(word, StringComparison.Ordinal);
        await Assert.That(start >= 0).IsTrue().Because($"'{word}' is not on the page: {text}");
        return [.. letters.Skip(start).Take(word.Length)];
    }

    private static (double R, double G, double B) Rgb(Letter letter)
    {
        var (r, g, b) = letter.Color.ToRGBValues();
        return (Math.Round(r, 2), Math.Round(g, 2), Math.Round(b, 2));
    }

    private static async Task<double> Size(IReadOnlyList<Letter> letters, string word) => Math.Round((await Of(letters, word))[0].PointSize, 1);

    private static DocumentTemplateException ParseFails(string frontMatter) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"---\n{frontMatter}---\n# Title\n"));

    [Test]
    public async Task WithoutStyles_HeadingsHaveTheBuiltInSizes_ToLevelFive()
    {
        var letters = Letters("# One\n\n## Two\n\n### Three\n\n#### Four\n\n##### Five\n\nBody\n");

        var sizes = new List<double>();
        foreach (var word in new[] { "One", "Two", "Three", "Four", "Five", "Body" })
        {
            sizes.Add(await Size(letters, word));
        }

        await Assert.That(sizes).IsEquivalentTo([18d, 14d, 12d, 11d, 10d, 10d], CollectionOrdering.Matching);
        foreach (var letter in await Of(letters, "Five"))
        {
            await Assert.That(letter.FontName).Contains("Bold", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task HeadingLevelSix_FailsValidation()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("###### Six\n"));

        await Assert.That(exception.Message).Contains("level must be between 1 and 5", StringComparison.Ordinal);
    }

    [Test]
    public async Task LevelStyle_OverridesHeading_KeyByKey()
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

        await Assert.That(await Size(letters, "Title")).IsEqualTo(26);
        foreach (var letter in await Of(letters, "Title"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.6, 0.0, 0.0));
            await Assert.That(letter.FontName).Contains("Times-Bold", StringComparison.Ordinal);
        }
        await Assert.That(await Size(letters, "Sub")).IsEqualTo(9);
        foreach (var letter in await Of(letters, "Sub"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.2, 0.4, 0.6));
            await Assert.That(letter.FontName).Contains("Times-Italic", StringComparison.Ordinal);
        }
        foreach (var letter in await Of(letters, "Body"))
        {
            await Assert.That(letter.FontName).Contains("Helvetica", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task StyledHeading_StaysAHeadingInATaggedPdf()
    {
        var bytes = DocumentTemplate.Parse("---\nstyles:\n  h1: { fontSize: 30 }\n---\n# Title\n\n#### Four\n").Render(new { }, new RenderSettings { Tagged = true });

        var text = System.Text.Encoding.Latin1.GetString(bytes);
        await Assert.That(text).Contains("/S /H1", StringComparison.Ordinal);
        await Assert.That(text).Contains("/S /H4", StringComparison.Ordinal);
    }

    [Test]
    public async Task HeadingCode_StaysInTheCodeFont()
    {
        var letters = Letters("---\nstyles:\n  heading:\n    fontName: Times\n---\n# Title `code`\n");

        foreach (var letter in await Of(letters, "code"))
        {
            await Assert.That(letter.FontName).Contains("Courier", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task Paragraph_TakesItsStyle_AndTheThemeTextColourBelowIt()
    {
        var letters = Letters("---\ntheme:\n  textColor: \"#336699\"\nstyles:\n  paragraph: { fontSize: 12, italic: true }\n---\n# Title\n\nBody\n");

        await Assert.That(await Size(letters, "Body")).IsEqualTo(12);
        foreach (var letter in await Of(letters, "Body"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.2, 0.4, 0.6));
            await Assert.That(letter.FontName).Contains("Oblique", StringComparison.Ordinal);
        }
        foreach (var letter in await Of(letters, "Title"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.2, 0.4, 0.6));
        }
    }

    [Test]
    public async Task ParagraphDirective_OverridesTheStyle()
    {
        var letters = Letters("---\nstyles:\n  paragraph: { fontSize: 12 }\n---\nIntro\n\n:::paragraph fontSize=8\nSmall\n:::\n");

        await Assert.That(await Size(letters, "Intro")).IsEqualTo(12);
        await Assert.That(await Size(letters, "Small")).IsEqualTo(8);
    }

    [Test]
    public async Task ListAndQuote_StyleTheirParagraphs_InnermostLast()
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

        foreach (var letter in await Of(letters, "Plain"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.0, 0.0, 0.0));
        }
        foreach (var letter in await Of(letters, "Quoted"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.6, 0.0, 0.0));
            await Assert.That(letter.FontName).Contains("Oblique", StringComparison.Ordinal);
        }
        foreach (var letter in await Of(letters, "Listed"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.33, 0.33, 0.33));
            await Assert.That(letter.FontName).Contains("Oblique", StringComparison.Ordinal);
        }
        await Assert.That(await Size(letters, "Item")).IsEqualTo(9);
        var marker = letters.First(letter => letter.Value == "\u2022");
        await Assert.That(Rgb(marker)).IsEqualTo((0.33, 0.33, 0.33));
        await Assert.That(Math.Round(marker.PointSize, 1)).IsEqualTo(9);
    }

    [Test]
    public async Task Code_TakesItsStyle()
    {
        var letters = Letters("---\nstyles:\n  code: { fontSize: 8, color: \"#336699\", fontName: Times }\n---\nIntro\n\n```\nprint\n```\n");

        await Assert.That(await Size(letters, "print")).IsEqualTo(8);
        foreach (var letter in await Of(letters, "print"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.2, 0.4, 0.6));
            await Assert.That(letter.FontName).Contains("Times", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task TableHeaderAndBody_TakeTheirStyles()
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

        await Assert.That(await Size(letters, "Name")).IsEqualTo(11);
        foreach (var letter in await Of(letters, "Name"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.0, 0.0, 0.0));
            await Assert.That(letter.FontName).DoesNotContain("Bold", StringComparison.Ordinal);
        }
        await Assert.That(await Size(letters, "Pen")).IsEqualTo(8);
        foreach (var letter in await Of(letters, "Pen"))
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.2, 0.4, 0.6));
        }
        var content = System.Text.Encoding.Latin1.GetString(document.GetPage(1).Operations
            .Select(operation => operation.ToString()).SelectMany(text => System.Text.Encoding.Latin1.GetBytes(text + "\n")).ToArray());
        await Assert.That(content).Contains("93333", StringComparison.Ordinal);
    }

    [Test]
    public async Task Spacing_MovesTheNextBlockDown()
    {
        var plain = Letters("# Title\n\nBody\n");
        var spaced = Letters("---\nstyles:\n  h1: { spaceAfter: 2 }\n---\n# Title\n\nBody\n");

        var gap = (await Of(plain, "Body"))[0].StartBaseLine.Y - (await Of(spaced, "Body"))[0].StartBaseLine.Y;
        await Assert.That(gap).IsBetween((2 - 0.25) * 72 / 2.54 - 0.5, (2 - 0.25) * 72 / 2.54 + 0.5);
    }

    [Test]
    public async Task HeadingAlignment_CentersHeadings_AndLeavesParagraphs()
    {
        var letters = Letters("---\nstyles:\n  heading:\n    alignment: center\n---\n# Title\n\nBody\n");

        var title = await Of(letters, "Title");
        var center = (title[0].StartBaseLine.X + title[^1].EndBaseLine.X) / 2;
        await Assert.That(center).IsBetween((595.28 / 2) - 2, (595.28 / 2) + 2);
        await Assert.That((await Of(letters, "Body"))[0].StartBaseLine.X).IsBetween(0, 80);
    }

    [Test]
    public async Task Brand_SetsStyles_AndTheTemplateOverridesThemPropertyByProperty()
    {
        var assets = new Templating.Assets.InMemoryAssetProvider(new Dictionary<string, byte[]>
        {
            ["brand.yml"] = "styles:\n  h1: { fontSize: 24, color: \"#336699\" }\n  heading:\n    alignment: right\n"u8.ToArray(),
        });
        var template = DocumentTemplate.Parse("---\nbrand: brand.yml\nstyles:\n  h1:\n    fontSize: 20\n---\n# Title\n", new TemplateOptions { Assets = assets });

        using var document = PdfDocument.Open(template.Render(new { }));
        var title = await Of([.. document.GetPage(1).Letters], "Title");
        await Assert.That(Math.Round(title[0].PointSize, 1)).IsEqualTo(20);
        foreach (var letter in title)
        {
            await Assert.That(Rgb(letter)).IsEqualTo((0.2, 0.4, 0.6));
        }
        await Assert.That(title[0].StartBaseLine.X > 300).IsTrue().Because("The brand's heading alignment puts the title on the right.");
    }

    [Test]
    [Arguments("theme:\n  headingColor: \"#000000\"\n", "theme.headingColor moved to styles.heading.color")]
    [Arguments("theme:\n  headingFontName: Times\n", "theme.headingFontName moved to styles.heading.fontName")]
    [Arguments("defaults:\n  paragraph:\n    alignment: left\n", "styles.paragraph.alignment")]
    [Arguments("styles:\n  h6:\n    fontSize: 9\n", "Unsupported front matter section 'styles.h6'")]
    [Arguments("styles:\n  code:\n    bold: true\n", "styles.code doesn't take 'bold'")]
    [Arguments("styles:\n  table:\n    body:\n      background: \"#EEEEEE\"\n", "styles.table.body doesn't take 'background'")]
    [Arguments("styles:\n  h1: { size: 9 }\n", "styles.h1 doesn't take 'size'")]
    [Arguments("styles:\n  h1:\n    bold: maybe\n", "styles.h1.bold takes 'true' or 'false'")]
    [Arguments("styles:\n  h1:\n    fontSize: 0\n", "styles.h1.fontSize must be greater than zero")]
    [Arguments("styles:\n  h1:\n    color: red\n", "styles.h1.color must be in #RRGGBB format")]
    [Arguments("styles:\n  quote:\n    alignment: middle\n", "styles.quote.alignment")]
    [Arguments("styles:\n  paragraph:\n    spaceAfter: -1\n", "styles.paragraph.spaceAfter can't be negative")]
    [Arguments("styles:\n  h1:\n    fontName: Nope\n", "styles.h1.fontName 'Nope'")]
    public async Task InvalidStyle_FailsParsing(string frontMatter, string message)
    {
        var exception = ParseFails(frontMatter);

        await Assert.That(exception.Message).Contains(message, StringComparison.Ordinal);
    }

    [Test]
    public async Task InvalidStyle_IsReportedAtItsLine()
    {
        var exception = ParseFails("styles:\n  h1: { fontSize: 9 }\n  h2:\n    color: red\n");

        await Assert.That(exception.Line).IsEqualTo(5);
    }

    [Test]
    public async Task StandardStyleFont_WithTextOutsideWinAnsi_FailsNamingTheStyle()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\nstyles:\n  h2:\n    fontName: Times\n---\n## \u0141\u00f3d\u017a\n").Render(new { }));

        await Assert.That(exception.Message).Contains("styles.h2.fontName", StringComparison.Ordinal);
    }
}
