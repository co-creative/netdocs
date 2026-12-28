using System.Globalization;
using Net.Code.Pdf.Templating;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The last names before 1.0, blocks kept together with <c>:::group</c>, single headings and floating figures (openspec
/// finish-the-book-format).
/// </summary>
public sealed class GroupsAndFloatsTests
{
    private const double Cm = 72d / 2.54d;

    // Lines of 12 pt, and room for exactly the given number of them.
    private static string Page(double lines, string styles = "", string page = "", string theme = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"---\npage:\n  width: 10\n  height: {(lines * 12 / Cm) + 4.001:0.####}\n  margins: 2\n{page}theme:\n  fontSize: 10\n  lineHeight: 1.2\n  pageNumberText: \"\"\n{theme}styles:\n  paragraph: {{ spaceAfter: 0 }}\n  caption: {{ fontSize: 10, spaceAfter: 0 }}\n{styles}---\n");

    // An image of the given height; the layout keeps 7.09 pt below it.
    private static string Image(double lines) => string.Create(
        CultureInfo.InvariantCulture,
        $"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='100pt' height='{lines * 12:0.##}pt'/%3E");

    private static string Figure(string name, double lines = 3, string more = " float=true") => $":::image path=\"{Image(lines)}\"{more}\n{name}\n:::\n\n";

    private static async Task<LayoutReport> Layout(string template) =>
        await DocumentTemplate.Parse(template).LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

    private static async Task<string> Pages(string template) => string.Join('|', (await Layout(template)).Pages.Select(page => string.Join(' ', page.Blocks
        .Where(block => block.Kind is not (LayoutBlockKind.TableRow or LayoutBlockKind.Header or LayoutBlockKind.Footer))
        .Select(block => block.Kind == LayoutBlockKind.Image ? "IMG" : block.Kind == LayoutBlockKind.Table ? "TABLE" : block.Text.Replace('\n', ' ')))));

    private static string Paragraph(string name, int lines, string prefix = "") =>
        string.Join('\n', Enumerable.Range(1, lines).Select(line => $"{prefix}{name}{line}")) + "\n\n";

    private static DocumentTemplateException Fails(string template) => Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template));

    private static string Fix(string template) => Templating.Diagnostics.TemplateFixer.Apply(
        template,
        includeUnsafe: false,
        text => Templating.Diagnostics.TemplateFixer.Diagnose(text, "t.md", new InMemoryAssetProvider(new Dictionary<string, byte[]>()))).Text;

    // --- Names ---------------------------------------------------------------------------------------------------

    [Test]
    public async Task FacingPages_TakeInnerAndOuterMargins()
    {
        var report = await Layout("---\npage:\n  margins: 2\n  marginInner: 3\n  marginOuter: 1\n  facingPages: true\n---\nOne\n\n:::pageBreak\n:::\n\nTwo\n");

        await Assert.That(report.Pages[0].Blocks[0].Box.X).IsEqualTo(3 * Cm).Within(0.01);
        await Assert.That(report.Pages[1].Blocks[0].Box.X).IsEqualTo(1 * Cm).Within(0.01);
    }

    [Test]
    [Arguments("  facingPages: true\n  marginLeft: 3\n", 4, "page.marginLeft is page.marginInner with page.facingPages", "  facingPages: true\n  marginInner: 3\n")]
    [Arguments("  marginRight: 3\n  facingPages: true\n", 3, "page.marginRight is page.marginOuter with page.facingPages", "  marginOuter: 3\n  facingPages: true\n")]
    [Arguments("  facingPages: true\n  margins: [1, 2, 3, 4]\n", 4, "write marginTop, marginOuter, marginBottom and marginInner", "  facingPages: true\n  marginTop: 1\n  marginOuter: 2\n  marginBottom: 3\n  marginInner: 4\n")]
    [Arguments("  facingPages: true\n  marginsCm: [1, 4, 3, 2]\n", 4, "page.marginsCm is now page.margins", "  facingPages: true\n  marginTop: 1\n  marginOuter: 2\n  marginBottom: 3\n  marginInner: 4\n")]
    [Arguments("  facingPages: true\n  footnotes: true\n", 4, "page.footnotes: true is now page.footnotes: page.", "  facingPages: true\n  footnotes: page\n")]
    [Arguments("  footnotes: false\n", 3, "page.footnotes: false is now page.footnotes: end.", "  footnotes: end\n")]
    public async Task ANameThatChanged_FailsWithTheNewOne_AndIsFixed(string page, int line, string message, string expected)
    {
        var error = Fails($"---\npage:\n{page}---\nText\n");

        await Assert.That(error.Message).Contains(message);
        await Assert.That(error.Line).IsEqualTo(line);
        await Assert.That(Fix($"---\npage:\n{page}---\nText\n")).IsEqualTo($"---\npage:\n{expected}---\nText\n");
    }

    [Test]
    public async Task InnerMargins_NeedFacingPages_AndFootnotesAPlace()
    {
        await Assert.That(Fails("---\npage:\n  marginInner: 3\n---\nText\n").Message).Contains("page.marginInner is for facing pages: set page.facingPages: true, or write page.marginLeft.");
        await Assert.That(Fails("---\npage:\n  footnotes: bottom\n---\nText\n").Message).Contains("page.footnotes takes page (at the bottom of the page), marked");
    }

    [Test]
    public async Task ABrandsMargins_AreCheckedWithTheTemplates()
    {
        DocumentTemplate Parse(string brand, string page) => DocumentTemplate.Parse(
            $"---\nbrand: brand.yml\npage:\n{page}---\nText\n",
            new TemplateOptions { Assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["brand.yml"] = System.Text.Encoding.UTF8.GetBytes(brand) }) });

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() => Parse("page:\n  marginLeft: 3\n", "  facingPages: true\n"));
        await Assert.That(error.Message).Contains("page.marginInner");
        await Assert.That(error.Line).IsEqualTo(2);

        var report = await Parse("page:\n  facingPages: true\n", "  marginInner: 3\n").LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);
        await Assert.That(report.Pages[0].Blocks[0].Box.X).IsEqualTo(3 * Cm).Within(0.01);
    }

    // --- Groups --------------------------------------------------------------------------------------------------

    [Test]
    public async Task AGroup_StaysOnOnePage()
    {
        await Assert.That(await Pages(Page(6) + Paragraph("a", 4) + ":::group\nb1\n\n> b2\n\n- b3\n:::\n")).IsEqualTo("a1 a2 a3 a4|b1 b2 \u2022 b3");
        await Assert.That(await Pages(Page(6) + Paragraph("a", 4) + ":::group\n" + Paragraph("b", 4, "> ") + ":::\n")).IsEqualTo("a1 a2 a3 a4|b1 b2 b3 b4");
        await Assert.That(await Pages(Page(4) + Paragraph("a", 2) + ":::group\n" + Paragraph("b", 6) + ":::\n")).IsEqualTo("a1 a2 b1 b2|b3 b4 b5 b6").Because("a group longer than a page splits");
    }

    [Test]
    public async Task AGroup_LiftsTheStylesOfItsBlocks()
    {
        var page = Page(6, "  quote: { keepTogether: true }\n") + Paragraph("a", 4);

        await Assert.That(await Pages(page + Paragraph("b", 4, "> "))).IsEqualTo("a1 a2 a3 a4|b1 b2 b3 b4");
        await Assert.That(await Pages(page + ":::group keepTogether=false\n" + Paragraph("b", 4, "> ") + ":::\n")).IsEqualTo("a1 a2 a3 a4 b1 b2|b3 b4");
    }

    [Test]
    [Arguments("", "a1 a2 a3 a4 b1|c1")]
    [Arguments(" keepWithNext=true", "a1 a2 a3 a4|b1 c1")]
    public async Task AGroup_StaysWithTheNextBlock_WhenAsked(string attribute, string expected)
    {
        await Assert.That(await Pages(Page(5) + Paragraph("a", 4) + $":::group{attribute}\n> b1\n:::\n\nc1\n")).IsEqualTo(expected);
    }

    [Test]
    [Arguments("  quote: { keepWithNext: true }\n", "> b1\n\n", "a1 a2 a3 a4|b1 c1")]
    [Arguments("  list: { keepWithNext: true }\n", "- b1\n\n", "a1 a2 a3 a4|\u2022 b1 c1")]
    [Arguments("  code: { keepWithNext: true, fontSize: 4 }\n", "```\nb1\n```\n\n", "a1 a2 a3 a4|b1 c1")]
    [Arguments("", ":::table keepWithNext=true header=false borders=none\n| |\n|---|\n| b1 |\n:::\n\n", "a1 a2 a3 a4|TABLE c1")]
    public async Task EveryBlock_CanStayWithTheNext(string styles, string block, string expected)
    {
        await Assert.That(await Pages(Page(5, styles) + Paragraph("a", 4) + block + "c1\n")).IsEqualTo(expected);
    }

    [Test]
    public async Task ATable_ThatStaysWithTheNext_TakesItsLastRowAlong()
    {
        const string Table = ":::table keepWithNext=true header=false\n| |\n|---|\n| r1 |\n| r2 |\n| r3 |\n:::\n\n";
        var report = await Layout(Page(5) + Table + "c1\n");

        await Assert.That(string.Join('|', report.Pages.Select(page => string.Join(' ', page.Blocks.Where(block => block.Kind != LayoutBlockKind.Table).Select(block => block.Text)))))
            .IsEqualTo("r1 r2|r3 c1");
    }

    // --- Headings ------------------------------------------------------------------------------------------------

    [Test]
    public async Task AHeadingDirective_ChangesOneHeading()
    {
        var page = Page(12, "  h1: { fontSize: 10, pageBreakBefore: true, spaceAfter: 0 }\n");
        var report = await Layout(page + ":::toc levels=1\n:::\n\n# One\n\n:::heading level=1 pageBreakBefore=false color=\"#FF0000\"\nTwo *b* {#second}\n:::\n\nSee [it](#second).\n\n# Three\n");

        await Assert.That(string.Join('|', report.Pages.Select(sheet => string.Join(' ', sheet.Blocks.Where(block => block.Kind == LayoutBlockKind.Heading).Select(block => block.Text)))))
            .IsEqualTo("|One Two b|Three");
        await Assert.That(report.Pages[0].Blocks[0].Text).Contains("Two b");
    }

    [Test]
    public async Task AHeadingStyle_LeavesTheBandsOutOnItsPages()
    {
        var report = await Layout(Page(12, "  h1: { pageBreakBefore: true, header: false }\n", theme: "  headerText: Book\n") + "# One\n\n:::pageBreak\n:::\n\ntext\n\n# Two\n");

        await Assert.That(string.Join(' ', report.Pages.Select(page => page.Blocks.Count(block => block.Kind == LayoutBlockKind.Header)))).IsEqualTo("0 1 0");
    }

    [Test]
    [Arguments("", "Directive 'heading' needs a level from 1 to 6")]
    [Arguments(" level=7", "Directive 'heading' needs a level from 1 to 6")]
    [Arguments(" level=1 pageBreakBefore=odd", "Directive 'heading' attribute 'pageBreakBefore' takes true, right, left, false, not 'odd'")]
    [Arguments(" level=1 size=3", "Directive 'heading' does not support attribute 'size'")]
    public async Task AHeadingDirective_NamesWhatIsWrong(string attributes, string message)
    {
        await Assert.That(Fails($":::heading{attributes}\nOne\n:::\n").Message).Contains(message);
        await Assert.That(Fails(":::heading level=1\n:::\n").Message).Contains("needs the heading's text");
    }

    // --- Floating figures ----------------------------------------------------------------------------------------

    [Test]
    [Arguments(2, "a1 a2 IMG fig|b1 b2 b3 b4 b5")]
    [Arguments(6, "a1 a2 a3 a4 a5 a6 b1 b2|IMG fig b3 b4 b5")]
    public async Task AFigureThatDoesNotFit_GoesToTheNextPage_AndTheTextFillsThisOne(int before, string expected)
    {
        // An image of 3 lines, the space below it and a caption take 4.6 lines.
        await Assert.That(await Pages(Page(8) + Paragraph("a", before) + Figure("fig") + Paragraph("b", 5))).IsEqualTo(expected);
    }

    [Test]
    public async Task Figures_KeepTheirOrder_AndComeBeforeAChapterAndTheEnd()
    {
        await Assert.That(await Pages(Page(7) + Paragraph("a", 5) + Figure("one") + Figure("two", 3) + "b1\n")).IsEqualTo("a1 a2 a3 a4 a5 b1|IMG one|IMG two");
        await Assert.That(await Pages(Page(7, "  h1: { fontSize: 10, pageBreakBefore: true }\n") + Paragraph("a", 5) + Figure("one") + "b1\n\n# Next\n")).IsEqualTo("a1 a2 a3 a4 a5 b1|IMG one|Next");
        await Assert.That(await Pages(Page(7) + Paragraph("a", 5) + Figure("one") + ":::pageBreak\n:::\n\nb1\n")).IsEqualTo("a1 a2 a3 a4 a5|IMG one|b1");
    }

    [Test]
    public async Task AFigure_DoesNotFloat_WithoutTheAttribute_OrInAGroup()
    {
        await Assert.That(await Pages(Page(7) + Paragraph("a", 5) + Figure("fig", more: "") + "b1\n")).IsEqualTo("a1 a2 a3 a4 a5|IMG fig b1");
        await Assert.That(await Pages(Page(7) + Paragraph("a", 5) + ":::group\n" + Figure("fig") + ":::\n\nb1\n")).IsEqualTo("a1 a2 a3 a4 a5|IMG fig b1");
    }

    [Test]
    public async Task AFigure_InTheMiddleOfAQuote_LeavesTheQuoteAsItIs()
    {
        // The quote continues below the figure, with its padding, at its own indent.
        var report = await Layout(Page(8, "  quote: { background: \"#EEEEEE\", padding: 0.2 }\n") + Paragraph("a", 5) + Figure("fig") + Paragraph("b", 6, "> "));

        var quote = report.Pages.SelectMany(page => page.Blocks.Where(block => block.Kind == LayoutBlockKind.Quote)).ToArray();
        await Assert.That(string.Join(' ', quote.Select(block => block.Text.Replace('\n', ' ')))).IsEqualTo("b1 b2 b3 b4 b5 b6");
        await Assert.That(quote.Select(block => block.Box.X).Distinct().Count()).IsEqualTo(1);
        var last = report.Pages[1].Blocks;
        await Assert.That(last[0].Kind).IsEqualTo(LayoutBlockKind.Image);
        await Assert.That(last[2].Box.Y).IsGreaterThanOrEqualTo(last[1].Box.Y + last[1].Box.Height + (0.2 * Cm) - 0.01);
    }

    [Test]
    public async Task ABoxedQuoteAfterAFigureThatMoved_KeepsTheSpaceAroundIt()
    {
        async Task<LayoutReportBlock> Title(string space)
        {
            var report = await Layout(Page(9, $"  quote: {{ background: \"#EEEEEE\", padding: 0.1{space} }}\n  h5: {{ spaceBefore: 0 }}\n") + Paragraph("a", 5) + Figure("fig") + ":::spacer height=0.4\n:::\n\n> ##### Title\n>\n> b1\n");
            await Assert.That(report.Pages[1].Blocks[0].Kind).IsEqualTo(LayoutBlockKind.Image);
            return report.Pages[0].Blocks.Single(block => block.Text == "Title");
        }

        await Assert.That((await Title(", boxSpaceBefore: 0.3")).Box.Y - (await Title(string.Empty)).Box.Y).IsEqualTo(0.3 * Cm).Within(0.01);
    }

    [Test]
    public async Task TheTextAfterAFigureThatMoved_ContinuesTheParagraphsBeforeIt()
    {
        const string Indented = "  paragraph: { spaceAfter: 0, firstLineIndent: 0.5 }\n";
        var page = Page(7).Replace("  paragraph: { spaceAfter: 0 }\n", Indented, StringComparison.Ordinal);

        double Indent(LayoutReport report) => report.Pages.SelectMany(sheet => sheet.Blocks).First(block => block.Text.StartsWith("b1", StringComparison.Ordinal)).Runs[0].Box.X - (2 * Cm);
        await Assert.That(Indent(await Layout(page + Paragraph("a", 5) + Figure("fig") + "b1\n"))).IsEqualTo(0.5 * Cm).Within(0.01);
        await Assert.That(Indent(await Layout(page + Paragraph("a", 5) + Figure("fig") + ":::spacer height=0.4\n:::\n\nb1\n"))).IsEqualTo(0.5 * Cm).Within(0.01);
        await Assert.That(await Pages(Page(7) + Paragraph("a", 5) + Figure("fig") + ":::spacer height=0.4\n:::\n\n" + Paragraph("b", 2))).IsEqualTo("a1 a2 a3 a4 a5 b1 b2|IMG fig").Because("the space below the figure goes with it");
        await Assert.That(Indent(await Layout(page + "a1\n\n" + Figure("fig") + "b1\n"))).IsEqualTo(0).Within(0.01);
    }

    [Test]
    public async Task ATaggedPdf_ReadsAFigureWhereTheTemplateHasIt()
    {
        var template = DocumentTemplate.Parse(Page(7).Replace("---\npage", "---\ntagged: true\npage", StringComparison.Ordinal) + Paragraph("a", 5) + Figure("fig", more: " float=true alt=\"A line\"") + "b1\n");

        await Assert.That(template.Render(new { })).IsNotEmpty();
    }

    [Test]
    [Arguments("float=true left=1 top=1", "is for the flow")]
    [Arguments("float=true keepWithNext=true", "takes float or keepWithNext, not both")]
    public async Task Float_IsForAFigureInTheFlow(string attributes, string message)
    {
        await Assert.That(Fails($":::image path=\"{Image(1)}\" {attributes}\n:::\n").Message).Contains(message);
    }

    [Test]
    public async Task AtEveryPageHeight_NothingIsLost_AndNothingOverlaps()
    {
        var body = string.Concat(Enumerable.Range(1, 30).Select(number => (number % 7) switch
        {
            0 => $"## h{number}x\n\n" + Paragraph($"p{number}x", 5),
            1 or 4 => Figure($"f{number}x[^{number}]", number % 5 + 1),
            2 => ":::group keepWithNext=true\n" + Paragraph($"p{number}x", 3, "> ") + ":::\n\n",
            3 => $":::table keepWithNext=true\n| H |\n|---|\n| t{number}x |\n| u{number}x |\n:::\n\n",
            5 => "> - " + $"p{number}x\n\n",
            _ => Paragraph($"p{number}x", number % 9 + 1),
        })) + string.Concat(Enumerable.Range(1, 30).Where(number => number % 7 is 1 or 4).Select(number => $"[^{number}]: note{number}x\n"));
        string? expected = null;
        for (var lines = 9d; lines < 30; lines += 0.7)
        {
            var report = await Layout(Page(lines, "  quote: { padding: 0.1, background: \"#EEEEEE\" }\n", "  footnotes: page\n") + body);
            var words = report.Pages
                .SelectMany(page => page.Blocks.Where(block => block.Kind is not (LayoutBlockKind.Table or LayoutBlockKind.TableRow)))
                .SelectMany(block => block.Text.Split(' ', '\n'))
                .Where(word => word.Contains('x', StringComparison.Ordinal))
                .Order(StringComparer.Ordinal);
            var all = string.Join(' ', words) + " " + report.Pages.Sum(page => page.Blocks.Count(block => block.Kind == LayoutBlockKind.Image));
            expected ??= all;
            await Assert.That(all).IsEqualTo(expected).Because($"{lines} lines");
            foreach (var page in report.Pages)
            {
                var boxes = page.Blocks.Where(block => block.Kind != LayoutBlockKind.Table).Select(block => block.Box).OrderBy(box => box.Y).ToArray();
                foreach (var (above, below) in boxes.Zip(boxes.Skip(1)))
                {
                    await Assert.That(above.Y + above.Height).IsLessThanOrEqualTo(below.Y + 0.01).Because($"{lines} lines, page {page.Number}");
                }
            }
        }
    }
}
