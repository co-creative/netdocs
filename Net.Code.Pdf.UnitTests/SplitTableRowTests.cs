using System.Globalization;
using Net.Code.Pdf.Templating;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Table rows that go on over the pages (openspec split-table-rows).</summary>
public sealed class SplitTableRowTests
{
    private const double Cm = 72d / 2.54d;

    // Room for a header row and a row of exactly the given number of lines.
    private static string Page(double lines, string more = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"---\ndocumentTitle: T\npage:\n  width: 10\n  height: {((lines + 1) * Line + (4 * Padding) + HeaderExtra) / Cm + 4.1:0.####}\n  margins: 2\n{more}theme:\n  fontSize: 10\n  lineHeight: 1.2\n  pageNumberText: \"\"\nstyles:\n  paragraph: {{ spaceAfter: 0 }}\n---\n");

    // The padding above and below a cell's text; a row of n lines is n * Line + 2 * Padding high.
    private const double Line = 11.56;
    private static readonly double Padding = Templating.Rendering.Layout.LayoutEngine.BodyRowVerticalPadding;
    private static readonly double HeaderExtra = 2 * (Templating.Rendering.Layout.LayoutEngine.HeaderRowVerticalPadding - Padding);

    private static string Cell(string name, int lines) => string.Join("<br>", Enumerable.Range(1, lines).Select(line => $"{name}{line}"));

    private static string Table(string options, params string[] rows) =>
        $":::table {options}\n| H |\n|---|\n{string.Concat(rows.Select(row => $"| {row} |\n"))}:::\n\n";

    private static async Task<LayoutReport> Layout(string template) =>
        await DocumentTemplate.Parse(template).LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

    private static string Texts(LayoutReport report) => string.Join('|', report.Pages.Select(page => string.Join(' ', page.Blocks
        .Where(block => block.Kind != LayoutBlockKind.Table)
        .Select(block => block.Text.Replace('\n', ' ')))));

    private static string Lines(string name, int from, int to) => string.Join(' ', Enumerable.Range(from, to - from + 1).Select(line => $"{name}{line}"));

    [Test]
    public async Task ARowTallerThanAPage_GoesOnOverThePages_BelowTheHeaderRow()
    {
        var report = await Layout(Page(10) + Table("zebra=true", Cell("a", 25)));

        await Assert.That(Texts(report)).IsEqualTo($"H {Lines("a", 1, 10)}|H {Lines("a", 11, 20)}|H {Lines("a", 21, 25)}");
        await Assert.That(report.Events.Count(change => change.Type == LayoutEventType.HeaderRepeated)).IsEqualTo(2);
    }

    [Test]
    public async Task OneLineLeft_TakesTheLineBeforeItAlong()
    {
        await Assert.That(Texts(await Layout(Page(10) + Table("", Cell("a", 11))))).IsEqualTo($"H {Lines("a", 1, 9)}|H a10 a11");
    }

    [Test]
    [Arguments("", "H b1 b2 b3 b4|H a1 a2 a3 a4 a5 a6 a7 a8")]
    [Arguments("splitRows=false", "H b1 b2 b3 b4|H a1 a2 a3 a4 a5 a6 a7 a8")]
    [Arguments("splitRows=true", "H b1 b2 b3 b4 a1 a2 a3 a4 a5|H a6 a7 a8")]
    public async Task ARowThatFitsAPage_OnlySplitsWhenItsTableSaysSo(string options, string pages)
    {
        // Ten lines and the padding of a second row, so nine or ten lines in two rows.
        await Assert.That(Texts(await Layout(Page(9.9) + Table(options, Cell("b", 4), Cell("a", 8))))).IsEqualTo(pages);
    }

    [Test]
    public async Task AShortRow_StaysWhole()
    {
        await Assert.That(Texts(await Layout(Page(6) + Table("splitRows=true", Cell("b", 3), Cell("a", 3))))).IsEqualTo("H b1 b2 b3|H a1 a2 a3");
    }

    [Test]
    public async Task OnlyOneLineFits_StartsTheNextPage()
    {
        await Assert.That(Texts(await Layout(Page(6.5) + Table("splitRows=true", Cell("b", 5), Cell("a", 6))))).IsEqualTo("H b1 b2 b3 b4 b5|H a1 a2 a3 a4 a5 a6");
    }

    [Test]
    public async Task TheFirstRow_StartsBelowTheTextBeforeTheTable()
    {
        var template = Page(10) + "Intro\n\n" + Table("splitRows=true", Cell("a", 10));

        await Assert.That(Texts(await Layout(template))).IsEqualTo($"Intro H {Lines("a", 1, 8)}|H a9 a10");
    }

    [Test]
    public async Task AllCellsBreakAtTheSameHeight_AndEveryPartHasItsBorders()
    {
        var report = await Layout(Page(5) + $"| H | I |\n|---|---|\n| {Cell("a", 8)} | {Cell("b", 2)} |\n");

        var rows = report.Pages.Select(page => page.Blocks.Last(block => block.Kind == LayoutBlockKind.TableRow)).ToArray();
        await Assert.That(rows.Select(row => row.Text.Replace('\n', ' '))).IsEquivalentTo(["a1 a2 a3 a4 a5 b1 b2", "a6 a7 a8"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(rows[0].Box.Height).IsEqualTo((5 * Line) + (2 * Padding)).Within(0.01);
        await Assert.That(rows[1].Box.Height).IsEqualTo((3 * Line) + (2 * Padding)).Within(0.01);
        await Assert.That(rows.Select(row => row.Row).Distinct()).HasSingleItem();
    }

    [Test]
    public async Task TheBlockKeptWithTheTable_GetsTheLastLinesOfTheRow()
    {
        var template = Page(8) + Table("keepWithNext=true", Cell("a", 16)) + "Next\n";

        await Assert.That(Texts(await Layout(template))).IsEqualTo($"H {Lines("a", 1, 8)}|H {Lines("a", 9, 14)}|H a15 a16 Next");
    }

    [Test]
    public async Task ANote_IsOnThePageOfItsLine()
    {
        var template = Page(10, "  footnotes: page\n") + $"| H |\n|---|\n| {Cell("a", 14)} [^n] |\n\n[^n]: Note\n";

        var report = await Layout(template);

        await Assert.That(report.Pages.Count).IsEqualTo(2);
        await Assert.That(report.Pages[0].Blocks.Any(block => block.Kind == LayoutBlockKind.Footnote)).IsFalse();
        await Assert.That(report.Pages[1].Blocks.Any(block => block.Kind == LayoutBlockKind.Footnote)).IsTrue();
    }

    [Test]
    public async Task ATaggedPdf_HasOneRow()
    {
        using var pdf = new PdfArchiveReader(DocumentTemplate.Parse(Page(5, "").Replace("page:", "tagged: true\npage:", StringComparison.Ordinal) + $"| H | I |\n|---|---|\n| {Cell("a", 12)} | b |\n").Render(new { }));

        await Assert.That(pdf.Document.NumberOfPages).IsEqualTo(3);
        await Assert.That((await TaggedPdfTests.StructureTree(pdf)).ToString()).IsEqualTo("Document(Table(THead(TR(TH,TH)),TBody(TR(TD,TD))))");
    }

    [Test]
    public async Task ALineTallerThanThePage_Fails_NamingTheRow()
    {
        var template = "---\npage:\n  width: 10\n  height: 6\n  margins: 2\nstyles:\n  table:\n    body: { fontSize: 90 }\n---\n" + Table("header=false", "x");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template).Render(new { }));

        await Assert.That(exception.Message).Contains("row 1 has lines", StringComparison.Ordinal);
    }

    [Test]
    public async Task AnotherValue_FailsNamingTheLine()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Text\n\n" + Table("splitRows=maybe", "x")));

        await Assert.That(exception.Line).IsEqualTo(3);
        await Assert.That(exception.Message).Contains("splitRows", StringComparison.Ordinal);
    }
}
