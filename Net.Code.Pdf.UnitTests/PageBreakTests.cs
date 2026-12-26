using System.Globalization;
using Net.Code.Pdf.Templating;
using TUnit.Assertions.Enums;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Where pages break: lines, blocks and headings kept together (openspec improve-page-breaks).</summary>
public sealed class PageBreakTests
{
    private const double Cm = 72d / 2.54d;

    // A page 10 cm wide with room for exactly the given number of lines of 12 pt.
    private static string Page(double lines, string more = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"---\npage:\n  width: 10\n  height: {(lines * 12 / Cm) + 4.001:0.####}\n  margins: [2, 1, 2, 1]\ntheme:\n  fontSize: 10\n  lineHeight: 1.2\nstyles:\n  paragraph: {{ spaceAfter: 0 }}\n{more}---\n");

    private static async Task<LayoutReport> Layout(string template) =>
        await DocumentTemplate.Parse(template).LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

    // Each page's body lines, such as "a1 a2|a3 a4".
    private static async Task<string> Pages(string template) => string.Join('|', (await Layout(template)).Pages.Select(page => string.Join(' ', page.Blocks
        .Where(block => block.Kind is not (LayoutBlockKind.Header or LayoutBlockKind.Footer or LayoutBlockKind.TableRow))
        .Select(block => block.Text.Replace('\n', ' ')))));

    // The lines a1 to an of one paragraph.
    private static string Paragraph(string name, int lines, string prefix = "") =>
        string.Join('\n', Enumerable.Range(1, lines).Select(line => $"{prefix}{name}{line}")) + "\n\n";

    // --- Lines ---------------------------------------------------------------------------------------------------

    [Test]
    [Arguments(6, 5, "a1 a2 a3 a4 a5|b1 b2")]
    [Arguments(6, 4, "a1 a2 a3 a4 b1 b2|b3 b4")]
    [Arguments(7, 4, "a1 a2 a3 a4 b1 b2 b3|b4 b5")]
    public async Task AParagraph_LeavesTwoLinesOnEachPage(int room, int before, string start)
    {
        var after = start.Contains("b5", StringComparison.Ordinal) ? 5 : 4;

        await Assert.That(await Pages(Page(room) + Paragraph("a", before) + Paragraph("b", after))).StartsWith(start);
    }

    [Test]
    public async Task ALongParagraph_FillsItsPages()
    {
        await Assert.That(await Pages(Page(4) + Paragraph("a", 11))).IsEqualTo("a1 a2 a3 a4|a5 a6 a7 a8|a9 a10 a11");
        await Assert.That(await Pages(Page(4) + Paragraph("a", 9))).IsEqualTo("a1 a2 a3 a4|a5 a6 a7|a8 a9");
    }

    [Test]
    public async Task AtEveryPageHeight_NoLineIsAlone_AndNothingIsLost()
    {
        var body = string.Concat(Enumerable.Range(1, 24).Select(number =>
        {
            var name = $"p{number}x";
            return (number % 6) switch
            {
                0 => $"## h{number}\n\n" + Paragraph(name, number % 9 + 1),
                1 => Paragraph(name, 2) + "---\n\n",
                2 => Paragraph(name, 4, "> ") + "\n",
                3 => Paragraph(name, 1).TrimEnd() + ":\n\n- " + $"item{number}\n\n",
                _ => Paragraph(name, number % 9 + 1),
            };
        }));
        var words = (await Pages(Page(200) + body)).Split(' ', '|', StringSplitOptions.RemoveEmptyEntries);

        for (var room = 7d; room <= 30; room += 0.5)
        {
            var label = string.Create(CultureInfo.InvariantCulture, $"room for {room} lines");
            var report = await Layout(Page(room, "  quote: { background: \"#EEEEEE\", padding: 0.1 }\n") + body);
            await Assert.That(report.Events).DoesNotContain(e => e.Type is LayoutEventType.Orphan or LayoutEventType.Widow).Because(label);
            await Assert.That(string.Join('|', report.Pages.Select(page => string.Join(' ', page.Blocks.Where(block => block.Kind is not LayoutBlockKind.Footer).Select(block => block.Text)))).Split(' ', '\n', '|').Where(word => word.Length != 0))
                .IsEquivalentTo(words, CollectionOrdering.Matching).Because(label);
            foreach (var page in report.Pages.SkipLast(1))
            {
                var last = page.Blocks.Last(block => block.Kind is not LayoutBlockKind.Footer);
                await Assert.That(last.Kind is LayoutBlockKind.Heading or LayoutBlockKind.Divider || last.Text.EndsWith(':')).IsFalse().Because($"{label}, page {page.Number} ends in '{last.Text}'");
                await Assert.That(last.Box.Y + last.Box.Height).IsLessThanOrEqualTo((2 * Cm) + (room * 12) + 0.1).Because(label);
            }
        }
    }

    // --- Blocks kept together ------------------------------------------------------------------------------------

    [Test]
    public async Task KeepTogether_MovesTheWholeBlock()
    {
        const int Room = 8;
        var filler = Paragraph("a", 5);
        await Assert.That(await Pages(Page(Room) + filler + Paragraph("b", 6))).IsEqualTo("a1 a2 a3 a4 a5 b1 b2 b3|b4 b5 b6");
        await Assert.That(await Pages(Page(Room) + filler + $":::paragraph keepTogether=true\n{Paragraph("b", 6).TrimEnd()}\n:::\n")).IsEqualTo("a1 a2 a3 a4 a5|b1 b2 b3 b4 b5 b6");
        await Assert.That(await Pages(Page(Room, "  quote: { keepTogether: true }\n") + filler + Paragraph("b", 2, "> ").TrimEnd() + "\n>\n" + Paragraph("c", 3, "> "))).IsEqualTo("a1 a2 a3 a4 a5|b1 b2 c1 c2 c3");
        await Assert.That(await Pages(Page(Room, "  list: { keepTogether: true }\n") + filler + "- b1\n- c1\n  c2\n  c3\n  c4\n")).IsEqualTo("a1 a2 a3 a4 a5 \u2022 b1|\u2022 c1 c2 c3 c4");
        await Assert.That(await Pages(Page(Room, "  code: { keepTogether: true, spaceBefore: 0.1 }\n") + filler + "```\nb1\nb2\nb3\nb4\n```\n")).IsEqualTo("a1 a2 a3 a4 a5|b1 b2 b3 b4");
    }

    [Test]
    public async Task KeepTogether_HoldsForATable_AndIsDroppedWhenItDoesNotFitOnAPage()
    {
        string Table(int rows) => ":::table keepTogether=true\n| H |\n|---|\n" + string.Concat(Enumerable.Range(1, rows).Select(row => $"| r{row} |\n")) + ":::\n";
        async Task<int[]> Rows(int rows) => (await Layout(Page(12) + Paragraph("a", 4) + Table(rows))).Pages
            .Select(page => page.Blocks.Count(block => block.Kind == LayoutBlockKind.TableRow)).ToArray();

        await Assert.That(await Rows(5)).IsEquivalentTo([0, 6], CollectionOrdering.Matching);
        await Assert.That((await Rows(20))[0]).IsGreaterThan(0);
    }

    // --- Kept with the next block --------------------------------------------------------------------------------

    [Test]
    public async Task AParagraphEndingInAColon_StaysWithTheListAfterIt()
    {
        await Assert.That(await Pages(Page(6) + Paragraph("a", 5) + "You need:\n\n- b1\n- b2\n")).IsEqualTo("a1 a2 a3 a4 a5|You need: \u2022 b1 \u2022 b2");

        // A long one takes its last two lines along.
        await Assert.That(await Pages(Page(6) + Paragraph("a", 6).TrimEnd() + ":\n\n- b1\n")).IsEqualTo("a1 a2 a3 a4|a5 a6: \u2022 b1");
    }

    [Test]
    public async Task KeepWithNext_SetsItForAnyParagraph_AndTurnsTheColonRuleOff()
    {
        await Assert.That(await Pages(Page(6) + Paragraph("a", 5) + ":::paragraph keepWithNext=true\nIntro\n:::\n\n- b1\n")).IsEqualTo("a1 a2 a3 a4 a5|Intro \u2022 b1");
        await Assert.That(await Pages(Page(6) + Paragraph("a", 5) + ":::paragraph keepWithNext=false\nIntro:\n:::\n\n- b1\n")).IsEqualTo("a1 a2 a3 a4 a5 Intro:|\u2022 b1");
    }

    [Test]
    public async Task KeptBlocksThatDoNotFitOnAPage_StayWhereTheyAre()
    {
        var chain = string.Concat(Enumerable.Range(1, 9).Select(number => $"c{number}:\n\n"));

        await Assert.That(await Pages(Page(4) + "a1\n\n" + chain)).StartsWith("a1 c1: c2: c3:|");
    }

    [Test]
    public async Task ADivider_StaysWithTheBlockAfterIt()
    {
        var report = await Layout(Page(8) + Paragraph("a", 6) + "---\n\n## Heading\n\nText\n");

        await Assert.That(report.Pages[0].Blocks).DoesNotContain(block => block.Kind == LayoutBlockKind.Divider);
        await Assert.That(report.Pages[1].Blocks[0].Kind).IsEqualTo(LayoutBlockKind.Divider);
        await Assert.That(report.Events).Contains(e => e.Cause == PageBreakCause.KeepWithNext);
    }

    [Test]
    [Arguments("", 0)]
    [Arguments(" keepWithNext=true", 1)]
    public async Task AnImage_StaysWithTheNextBlockWhenAsked(string attribute, int page)
    {
        const string Rule = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='100pt' height='6pt'/%3E";
        var report = await Layout(Page(6) + Paragraph("a", 5) + $":::image path=\"{Rule}\" height=0.2{attribute}\n:::\n\n# Heading\n");

        await Assert.That(report.Pages[page].Blocks).Contains(block => block.Kind == LayoutBlockKind.Image);
        await Assert.That(report.Pages[1].Blocks).Contains(block => block.Kind == LayoutBlockKind.Heading);
    }

    [Test]
    [Arguments("left=1 top=1 keepTogether=true", "keepTogether")]
    [Arguments("left=1 top=1 keepWithNext=true", "keepWithNext")]
    public async Task APositionedParagraph_TakesNeither(string attributes, string name)
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($":::paragraph {attributes}\nText\n:::\n"));

        await Assert.That(error.Message).Contains($"'{name}'").And.Contains("fixed position");
    }

    // --- Spacers and headings that start a page ------------------------------------------------------------------

    [Test]
    public async Task ASpacer_IsLeftOutAtTheTopOfAPageTheLayoutStarted()
    {
        const string Spacer = ":::spacer height=1\n:::\n\n";
        var full = await Layout(Page(6) + Paragraph("a", 6) + Spacer + "b1\n");
        var explicitBreak = await Layout(Page(6) + "a1\n\n:::pageBreak\n:::\n\n" + Spacer + "b1\n");
        var first = await Layout(Page(6) + Spacer + "b1\n");

        double Top(LayoutReportPage page) => page.Blocks.First(block => block.Text == "b1").Box.Y;
        await Assert.That(Top(full.Pages[1])).IsEqualTo(2 * Cm).Within(0.01);
        await Assert.That(Top(explicitBreak.Pages[1])).IsEqualTo(3 * Cm).Within(0.01);
        await Assert.That(Top(first.Pages[0])).IsEqualTo(3 * Cm).Within(0.01);
    }

    [Test]
    public async Task PageBreakBefore_StartsChaptersOnTheirSide_WithTheirSpaceBefore()
    {
        var report = await Layout(Page(12, "  h1: { fontSize: 10, pageBreakBefore: right, spaceBefore: 1 }\n  h2: { fontSize: 10, pageBreakBefore: true }\n") +
            "# One\n\na1\n\n# Two\n\n## Part\n\nb1\n\n:::pageBreak\n:::\n\n# Three\n");

        await Assert.That(string.Join('|', report.Pages.Select(page => string.Join(' ', page.Blocks.Where(block => block.Kind != LayoutBlockKind.Footer).Select(block => block.Text)))))
            .IsEqualTo("One a1||Two|Part b1|Three");
        await Assert.That(report.Pages[1].Blocks).IsEmpty().Because("a blank page has no footer");
        foreach (var number in new[] { 0, 2, 4 })
        {
            await Assert.That(report.Pages[number].Blocks[0].Box.Y).IsEqualTo(3 * Cm).Within(0.01);
        }

        await Assert.That(report.Pages[3].Blocks[0].Box.Y).IsEqualTo(2 * Cm).Within(0.01);
    }

    [Test]
    [Arguments(":::pageBreak side=right\n:::\n\n", 2)]
    [Arguments(":::pageBreak\n:::\n\n", 2)]
    [Arguments("", 0)]
    public async Task PageBreakBefore_StartsNoSecondPage_AfterASpacer(string before, int page)
    {
        var report = await Layout(Page(12, "  h1: { fontSize: 10, pageBreakBefore: right, spaceBefore: 1 }\n") +
            (before.Length > 0 ? "a1\n\n" : "") + before + ":::spacer height=0.5\n:::\n\n:::spacer height=0.5\n:::\n\n# One\n\nb1\n");

        await Assert.That(report.Pages.Count).IsEqualTo(page + 1);
        await Assert.That(report.Pages[page].Blocks[0].Text).IsEqualTo("One");
        await Assert.That(report.Pages[page].Blocks[0].Box.Y).IsEqualTo(4 * Cm).Within(0.01).Because("the spacers' 1 cm stays above the heading's own");
    }

    [Test]
    public async Task PageBreakBefore_AfterTextAndASpacer_StartsAPage()
    {
        await Assert.That(await Pages(Page(12, "  h1: { fontSize: 10, pageBreakBefore: true }\n") + "a1\n\n" + ":::spacer height=0.5\n:::\n\n# One\n")).IsEqualTo("a1|One");
    }

    [Test]
    public async Task PageBreakBefore_TakesItsValuesOnly()
    {
        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("---\nstyles:\n  h1: { pageBreakBefore: odd }\n---\n# One\n"));

        await Assert.That(error.Message).Contains("styles.h1.pageBreakBefore takes true, right, left, false, not 'odd'");
        await Assert.That(error.Line).IsEqualTo(3);
        await Assert.That(await Pages(Page(12, "  heading: { pageBreakBefore: true }\n  h2: { pageBreakBefore: false }\n") + "# One\n\n## Two\n\n# Three\n")).IsEqualTo("One Two|Three");
    }
}
