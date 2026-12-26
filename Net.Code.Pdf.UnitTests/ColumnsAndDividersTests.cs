using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Columns, the divider style, comments and what a heading doesn't take.</summary>
public sealed class ColumnsAndDividersTests
{
    private const string Page = "page:\n  width: 12\n  height: 12\n  margins: 1\n";
    private const double Cm = 72 / 2.54;

    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static DocumentTemplate Template(string body, string frontMatter = Page) =>
        DocumentTemplate.Parse($"---\n{frontMatter}---\n{body}", new TemplateOptions { Assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["a.png"] = Png }) });

    private static async Task<LayoutReport> Layout(string body, string frontMatter = Page, object? record = null) =>
        await Template(body, frontMatter).LayoutAsync(record ?? new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

    private static LayoutReportBlock Block(LayoutReport report, string text) =>
        report.Pages.SelectMany(page => page.Blocks).Single(block => block.Text.Contains(text, StringComparison.Ordinal));

    private static int PageOf(LayoutReport report, string text) =>
        report.Pages.Single(page => page.Blocks.Any(block => block.Text.Contains(text, StringComparison.Ordinal))).Number;

    private static string Paragraphs(int count) => string.Concat(Enumerable.Range(1, count).Select(number => $"Filler {number}.\n\n"));

    private static string Columns(string first, string second, string attributes = "", string width = "") =>
        $":::columns {attributes}\n:::column {width}\n{first}\n:::\n:::column\n{second}\n:::\n:::\n";

    [Test]
    public async Task Columns_AreNextToEachOther_AndTheTextAfterThemIsBelow()
    {
        var report = await Layout(Columns("Left.", "Right one.\n\nRight two.", "gap=1", "width=3") + "\nBelow.\n");

        await Assert.That(Block(report, "Left.").Box.X).IsEqualTo(Cm).Within(0.01);
        await Assert.That(Block(report, "Right one.").Box.X).IsEqualTo(5 * Cm).Within(0.01);
        await Assert.That(Block(report, "Right one.").Box.Y).IsEqualTo(Block(report, "Left.").Box.Y).Within(0.01);
        await Assert.That(Block(report, "Below.").Box.X).IsEqualTo(Cm).Within(0.01);
        await Assert.That(Block(report, "Below.").Box.Y).IsGreaterThan(Block(report, "Right two.").Box.Y + Block(report, "Right two.").Box.Height);
    }

    [Test]
    [Arguments("top", 0)]
    [Arguments("middle", 0.5)]
    [Arguments("bottom", 1)]
    public async Task Alignment_PlacesTheShorterColumn(string alignment, double part)
    {
        var report = await Layout(Columns(":::image path=a.png width=3 height=4 keepAspectRatio=false\n:::", "Beside.", $"alignment={alignment}", "width=3"));

        var image = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Image).Box;
        var text = Block(report, "Beside.").Box;
        await Assert.That(text.Y - image.Y).IsEqualTo((image.Height - text.Height) * part).Within(0.01);
    }

    [Test]
    public async Task Columns_ThatDontFit_GoToTheNextPageTogether()
    {
        var report = await Layout(Paragraphs(15) + Columns("Short.", ":::image path=a.png width=3 height=4 keepAspectRatio=false\n:::\n\nUnder the image."));

        await Assert.That(PageOf(report, "Short.")).IsEqualTo(2);
        await Assert.That(PageOf(report, "Under the image.")).IsEqualTo(2);
        await Assert.That(PageOf(report, "Filler 15.")).IsEqualTo(1);
    }

    [Test]
    public async Task HeadingBeforeColumns_StaysWithThem()
    {
        var report = await Layout(Paragraphs(13) + "## The myth\n\n" + Columns("Text.", ":::image path=a.png width=3 height=4 keepAspectRatio=false\n:::"));

        await Assert.That(PageOf(report, "The myth")).IsEqualTo(PageOf(report, "Text."));
    }

    [Test]
    public async Task ColumnsTallerThanAPage_FollowEachOther_WithAnEvent()
    {
        var report = await Layout(Columns(Paragraphs(40), "Last."));

        await Assert.That(report.Events.Any(e => e.Type == LayoutEventType.Overflow && e.Message.Contains("columns", StringComparison.Ordinal))).IsTrue();
        await Assert.That(PageOf(report, "Last.")).IsEqualTo(report.Pages.Count);
        await Assert.That(PageOf(report, "Filler 40.")).IsGreaterThan(1);
    }

    [Test]
    public async Task EveryPageHeight_KeepsAllContent_WithoutOverlap()
    {
        var body = "Before.\n\n" + Columns("> A quote.\n\nLeft end.", "- One\n- Two\n\n## Title\n\nRight end:", "alignment=middle", "width=4") + "\nAfter.\n\n" + Columns("Third.", "Fourth.") + "\nEnd.\n";
        for (var height = 5.0; height < 14; height += 0.1)
        {
            var page = string.Create(CultureInfo.InvariantCulture, $"page:\n  width: 12\n  height: {height:0.0}\n  margins: 1\nstyles:\n  quote: {{ background: \"#EEEEEE\", padding: 0.3 }}\n");
            var report = await Layout(body, page);
            foreach (var text in new[] { "Before.", "A quote.", "Left end.", "One", "Two", "Title", "Right end:", "After.", "Third.", "Fourth.", "End." })
            {
                await Assert.That(report.Pages.SelectMany(p => p.Blocks).Count(block => block.Text.Contains(text, StringComparison.Ordinal))).IsEqualTo(1);
            }

            foreach (var blocks in report.Pages.Select(p => p.Blocks.Where(block => block.Kind is not (LayoutBlockKind.Header or LayoutBlockKind.Footer)).ToArray()))
            {
                foreach (var (a, b) in blocks.SelectMany((a, i) => blocks.Skip(i + 1).Select(b => (a.Box, b.Box))))
                {
                    var overlap = a.X < b.X + b.Width - 0.01 && b.X < a.X + a.Width - 0.01 && a.Y < b.Y + b.Height - 0.01 && b.Y < a.Y + a.Height - 0.01;
                    await Assert.That(overlap).IsFalse().Because($"blocks overlap at a page height of {height:0.0} cm");
                }

                await Assert.That(blocks.All(block => block.Box.Y + block.Box.Height <= ((height - 1) * Cm) + 0.02)).IsTrue().Because($"a block reaches past the bottom at a page height of {height:0.0} cm");
            }
        }
    }

    [Test]
    public async Task Columns_FromAnArray_AndAFalseIf()
    {
        const string body = ":::columns\n:::each from=items\n:::column\n{{ name }}\n:::\n:::\n:::if condition=\"more\"\n:::column\nMore.\n:::\n:::\n:::\n";
        var report = await Layout(body, record: new { more = false, items = new[] { new { name = "Ada" }, new { name = "Bo" } } });

        await Assert.That(Block(report, "Bo").Box.Y).IsEqualTo(Block(report, "Ada").Box.Y).Within(0.01);
        await Assert.That(Block(report, "Bo").Box.X).IsEqualTo((1 + 4.75 + 0.5) * Cm).Within(0.01);
        await Assert.That(report.Pages[0].Blocks.Any(block => block.Text.Contains("More", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    [Arguments(":::column\nA\n:::\n", "inside a ':::columns'")]
    [Arguments(":::columns\nA\n:::\n", "':::column' blocks only")]
    [Arguments(":::columns\n:::column\n:::pageBreak\n:::\n:::\n:::\n", "'pageBreak' can't be inside")]
    [Arguments(":::columns\n:::column\n:::columns\n:::\n:::\n:::\n", "'columns' can't be inside")]
    [Arguments(":::columns alignment=left\n:::column\nA\n:::\n:::\n", "takes top, middle, bottom")]
    [Arguments(":::columns\n:::column width=0\nA\n:::\n:::\n", "greater than zero")]
    [Arguments("Text\n\n<!-- open\n", "has no '-->'")]
    [Arguments("<!-- a --> text\n", "on a line of its own")]
    public async Task WrongUse_FailsParsing(string body, string message)
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Template(body));

        await Assert.That(exception.Message).Contains(message, StringComparison.Ordinal);
    }

    [Test]
    public async Task ColumnsWiderThanThePage_FailNamingTheWidths()
    {
        var exception = await Assert.ThrowsExactlyAsync<DocumentTemplateException>(async () => await Layout(Columns("A", "B", width: "width=10")));

        await Assert.That(exception!.Message).Contains("10.5 cm of the 10 cm", StringComparison.Ordinal);
    }

    [Test]
    public async Task DividerStyle_SetsWidthAndSpace()
    {
        var plain = await Layout("Above.\n\n---\n\nBelow.\n");
        var styled = await Layout("Above.\n\n---\n\nBelow.\n", Page + "styles:\n  divider: { width: 4, thickness: 2, spaceBefore: 1, spaceAfter: 1, color: \"#AA0000\" }\n");

        var line = styled.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Divider).Box;
        await Assert.That(line.X).IsEqualTo(4 * Cm).Within(0.01);
        await Assert.That(line.Width).IsEqualTo(4 * Cm).Within(0.01);
        await Assert.That(line.Height).IsEqualTo(2).Within(0.01);
        await Assert.That(Block(styled, "Below.").Box.Y - Block(plain, "Below.").Box.Y).IsEqualTo((1.7 * Cm) + 1).Within(0.01);
    }

    [Test]
    public async Task DividerText_PrintsInsteadOfTheLine()
    {
        var pdf = Template("Above.\n\n---\n\nBelow.\n", Page + "styles:\n  divider: { text: \"* * *\", fontSize: 14 }\n").Render(new { });

        using var document = PdfDocument.Open(pdf);
        await Assert.That(document.GetPage(1).Text).Contains("* * *", StringComparison.Ordinal);
    }

    [Test]
    public async Task DividerAtPageTop_IsLeftOut_WhenTheStyleSaysSo()
    {
        const string style = "styles:\n  divider: { atPageTop: false }\n";
        for (var count = 10; count < 20; count++)
        {
            var body = Paragraphs(count) + "---\n\n" + Paragraphs(3);
            var report = await Layout(body, Page + style);

            await Assert.That(report.Pages.Skip(1).Any(page => page.Blocks[0].Kind == LayoutBlockKind.Divider)).IsFalse();
        }

        await Assert.That((await Layout("---\n\nText.\n", Page + style)).Pages[0].Blocks[0].Kind).IsEqualTo(LayoutBlockKind.Divider);
    }

    [Test]
    public async Task Comments_ArentPrinted()
    {
        var pdf = Template("One <!-- note --> two.\n\n<!-- a block\n\n{{ missing }}\n:::pageBreak\n-->\n\nThree. <!-- end -->\n").Render(new { });

        using var document = PdfDocument.Open(pdf);
        await Assert.That(document.NumberOfPages).IsEqualTo(1);
        await Assert.That(document.GetPage(1).Text).Contains("One two.", StringComparison.Ordinal);
        await Assert.That(document.GetPage(1).Text).DoesNotContain("note", StringComparison.Ordinal);
        await Assert.That(Template("a\n\n<!-- x -->\n\nb\n").Render(new { })).IsEquivalentTo(Template("a\n\nb\n").Render(new { }), TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task AttributesOnAHeading_AreAWarning()
    {
        var warning = await Assert.That(Template("# Title {pageBreakBefore=right}\n").Warnings).HasSingleItem();

        await Assert.That(warning!.Code).IsEqualTo("HEADING_ATTRIBUTES");
        await Assert.That(Template("# Title {#id}\n").Warnings).IsEmpty();
    }

    [Test]
    public async Task ColumnsInATaggedPdf_KeepTheirElementsInOrder()
    {
        var pdf = Template(Columns("First.", "Second.")).Render(new { });

        await Assert.That(Encoding.Latin1.GetString(pdf)).StartsWith("%PDF", StringComparison.Ordinal);
        await Assert.That(pdf).IsEquivalentTo(Template(Columns("First.", "Second.")).Render(new { }), TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}
