using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Outline;

namespace Net.Code.Pdf.UnitTests;

/// <summary>What a book needs (issue #3): page sizes, heading links, outline, table of contents, footnotes.</summary>
public sealed class BookOutputTests
{
    private static byte[] Render(string template) => DocumentTemplate.Parse(template).Render(new { });

    private static DocumentTemplateException ParseFails(string template) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse(template));

    [Test]
    [Arguments("A5", 419.53, 595.28)]
    [Arguments("a6", 297.64, 419.53)]
    [Arguments("B5", 498.9, 708.66)]
    [Arguments("Legal", 612d, 1008d)]
    [Arguments("Executive", 522d, 756d)]
    [Arguments("A3", 841.89, 1190.55)]
    public async Task NamedPageSize_SetsTheMediaBox(string size, double width, double height)
    {
        using var document = PdfDocument.Open(Render($"---\npage:\n  size: {size}\n---\n# Title\n"));

        var box = document.GetPage(1).MediaBox.Bounds;
        await Assert.That(Math.Round(box.Width, 2)).IsEqualTo(width);
        await Assert.That(Math.Round(box.Height, 2)).IsEqualTo(height);
    }

    [Test]
    public async Task WidthAndHeight_WinOverTheNamedSize()
    {
        using var document = PdfDocument.Open(Render("---\npage:\n  size: A4\n  widthCm: 15.24\n  heightCm: 22.86\n---\n# Title\n"));

        var box = document.GetPage(1).MediaBox.Bounds;
        await Assert.That(Math.Round(box.Width, 2)).IsEqualTo(432d);
        await Assert.That(Math.Round(box.Height, 2)).IsEqualTo(648d);
    }

    [Test]
    public async Task WidthWithoutHeight_FailsValidation()
    {
        var exception = ParseFails("---\npage:\n  widthCm: 15\n---\n# Title\n");

        await Assert.That(exception.Message).Contains("page.widthCm and page.heightCm must be set together", StringComparison.Ordinal);
    }

    [Test]
    public async Task TinyPage_FailsValidation()
    {
        var exception = ParseFails("---\npage:\n  widthCm: 2\n  heightCm: 20\n---\n# Title\n");

        await Assert.That(exception.Message).Contains("page.widthCm must be between 5 and 200 cm", StringComparison.Ordinal);
    }

    [Test]
    public async Task UnknownPageSize_ListsTheNames()
    {
        var exception = ParseFails("---\npage:\n  size: A9\n---\n# Title\n");

        await Assert.That(exception.Message).Contains("'A5'", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("page.widthCm and page.heightCm", StringComparison.Ordinal);
    }

    private static int[] LinkPages(PdfDocument document, int page) =>
        [.. document.GetPage(page).GetAnnotations()
            .Select(annotation => annotation.Action)
            .OfType<GoToAction>()
            .Select(action => action.Destination.PageNumber)];

    [Test]
    public async Task LinkToAHeading_GoesToItsPage()
    {
        const string Template = "# Book\n\nSee [money](#geld-én-krediet) and [the end](#end).\n\n:::pageBreak\n:::\n\n## Geld én krediet\n\n" +
            ":::pageBreak\n:::\n\n## The last part {#end}\n\nText.\n";

        using var document = PdfDocument.Open(Render(Template));

        await Assert.That(LinkPages(document, 1)).IsEquivalentTo([2, 3], CollectionOrdering.Matching);
        await Assert.That(document.GetPage(3).Text).Contains("The last part", StringComparison.Ordinal);
        await Assert.That(document.GetPage(3).Text).DoesNotContain("{#end}", StringComparison.Ordinal);
    }

    [Test]
    public async Task RepeatedHeadingText_GetsNumberedIds()
    {
        const string Template = "# Notes\n\n:::pageBreak\n:::\n\n# Notes\n\n[first](#notes) [second](#notes-1)\n";

        using var document = PdfDocument.Open(Render(Template));

        await Assert.That(LinkPages(document, 2)).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
    }

    [Test]
    public async Task LinkToAnUnknownId_FailsWithTheLine()
    {
        var template = DocumentTemplate.Parse("# Money\n\nSee [it](#mony).\n");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }));

        await Assert.That(exception.Message).Contains("no heading has the id 'mony'. Did you mean '#money'?", StringComparison.Ordinal);
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    public async Task DuplicateExplicitIds_Fail()
    {
        var template = DocumentTemplate.Parse("# One {#x}\n\n# Two {#x}\n");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { }));

        await Assert.That(exception.Message).Contains("The heading id 'x' is already the id of the heading at line 1", StringComparison.Ordinal);
    }

    [Test]
    public async Task WithoutInternalLinksOrOutline_TheBytesDontDependOnHeadings()
    {
        var withHeading = Render("# Title\n\nText [site](https://example.com).\n");

        using var document = PdfDocument.Open(withHeading);

        await Assert.That(document.TryGetBookmarks(out _)).IsFalse();
        await Assert.That(System.Text.Encoding.ASCII.GetString(withHeading)).DoesNotContain("/Dest", StringComparison.Ordinal);
    }

    [Test]
    public async Task Outline_NestsHeadingsUpToItsLevel()
    {
        const string Template = "---\noutline: 2\n---\n# Één\n\n## Twee\n\n### Drie\n\n:::pageBreak\n:::\n\n# Vier\n";

        var bytes = Render(Template);
        using var document = PdfDocument.Open(bytes);

        await Assert.That(document.TryGetBookmarks(out var bookmarks)).IsTrue();
        var roots = bookmarks!.Roots.ToArray();
        await Assert.That(roots.Select(root => root.Title)).IsEquivalentTo(["Één", "Vier"], CollectionOrdering.Matching);
        var child = await Assert.That(roots[0].Children).HasSingleItem();
        await Assert.That(child!.Title).IsEqualTo("Twee");
        await Assert.That(child.Children).IsEmpty();
        await Assert.That(((DocumentBookmarkNode)roots[1]).PageNumber).IsEqualTo(2);
        await Assert.That(System.Text.Encoding.ASCII.GetString(bytes)).Contains("/PageMode /UseOutlines", StringComparison.Ordinal);
    }

    [Test]
    public async Task Outline_TakesTrueFalseOrALevel()
    {
        var exception = ParseFails("---\noutline: 7\n---\n# Title\n");

        await Assert.That(exception.Message).Contains("outline takes 'true', 'false' or a number of heading levels from 1 to 5", StringComparison.Ordinal);
        using var document = PdfDocument.Open(Render("---\noutline: true\n---\n# A\n\n##### E\n"));
        await Assert.That(document.TryGetBookmarks(out var bookmarks)).IsTrue();
        await Assert.That(bookmarks!.GetNodes().Count()).IsEqualTo(2);
    }

    [Test]
    public async Task Outline_IsDeterministic()
    {
        const string Template = "---\noutline: true\n---\n# A\n\n[b](#b)\n\n## B\n";

        await Assert.That(Render(Template)).IsEquivalentTo(Render(Template), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Toc_ListsTheHeadingsAfterIt_WithTheirPages()
    {
        const string Template = "# Inhoud\n\n:::toc levels=2\n:::\n\n:::pageBreak\n:::\n\n# One\n\n## One point one\n\n### Deep\n\n" +
            ":::pageBreak\n:::\n\n# Two\n";

        using var document = PdfDocument.Open(Render(Template));

        var first = document.GetPage(1).GetWords().Select(word => word.Text).ToArray();
        await Assert.That(string.Join(" ", first)).IsEqualTo("Inhoud One 2 One point one 2 Two 3 1 / 3");
        await Assert.That(LinkPages(document, 1)).IsEquivalentTo([2, 2, 2, 2, 3, 3], CollectionOrdering.Any);
    }

    [Test]
    public async Task Toc_NumbersAreRightAligned_AndEntriesIndentedByLevel()
    {
        const string Template = "---\npage:\n  marginsCm: [2, 2, 2, 2]\n---\n:::toc\n:::\n\n# A\n\n## B\n";

        using var document = PdfDocument.Open(Render(Template));

        var words = document.GetPage(1).GetWords().ToArray();
        var a = words.First(word => word.Text == "A");
        var b = words.First(word => word.Text == "B");
        var numbers = words.Where(word => word.Text == "1").ToArray();
        var right = document.GetPage(1).Width - (2 * 72 / 2.54);
        await Assert.That(numbers.Length).IsGreaterThanOrEqualTo(2);
        await Assert.That(Math.Abs(numbers[0].BoundingBox.Right - right)).IsLessThan(1.0);
        await Assert.That(b.BoundingBox.Left - a.BoundingBox.Left).IsGreaterThan(13d);
    }

    [Test]
    public async Task Toc_LevelsOutOfRange_Fail()
    {
        var exception = ParseFails(":::toc levels=6\n:::\n\n# A\n");

        await Assert.That(exception.Message).Contains("'levels' must be a heading level from 1 to 5", StringComparison.Ordinal);
    }

    [Test]
    public async Task Footnotes_NumberInReferenceOrder_AndPrintAtTheEnd()
    {
        const string Template = "Prices rise[^b] and fall[^a]. Again[^b].\n\n[^a]: Note A.\n[^b]: Note *B*,\n  on two lines.\n\nThe end.\n";

        using var document = PdfDocument.Open(Render(Template));

        var text = document.GetPage(1).Text;
        await Assert.That(text).StartsWith("Prices rise1 and fall2. Again1.The end.1.Note B,on two lines.2.Note A.", StringComparison.Ordinal);
        await Assert.That(LinkPages(document, 1)).IsEquivalentTo([1, 1, 1], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FootnoteReference_IsSuperscript()
    {
        using var document = PdfDocument.Open(Render("Text[^1]\n\n[^1]: The note.\n"));

        var letters = document.GetPage(1).Letters;
        var t = letters.First(letter => letter.Value == "T");
        var one = letters.First(letter => letter.Value == "1");
        await Assert.That(Math.Round(one.PointSize, 2)).IsEqualTo(6.5);
        await Assert.That(Math.Round(one.StartBaseLine.Y - t.StartBaseLine.Y, 2)).IsEqualTo(3.5);
    }

    [Test]
    public async Task FootnotesInATable_AreNumberedRowByRow_AndPrint()
    {
        const string Template = "| A[^a] | B |\n|---|---|\n| x[^b] | y[^c] |\n\nText[^d].\n\n[^d]: note d\n[^c]: note c\n[^b]: note b\n[^a]: note a\n";
        var report = await DocumentTemplate.Parse(Template).LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var texts = report.Pages[0].Blocks.Where(block => block.Line is not null && block.Text.Length > 0).Select(block => block.Text);
        await Assert.That(texts).IsEquivalentTo(
            ["A1 B", "x2 y3", "Text4.", "1. note a", "2. note b", "3. note c", "4. note d"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task FootnoteInAHeading_StaysOutOfItsTitle()
    {
        const string Template = "---\noutline: true\ntheme:\n  headerText: \"{h1}\"\n---\n:::toc\n:::\n\n# Money[^a]\n\nSee [money](#money).\n\n[^a]: note\n";
        using var document = PdfDocument.Open(Render(Template));
        var report = await DocumentTemplate.Parse(Template).LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(document.TryGetBookmarks(out var bookmarks)).IsTrue();
        await Assert.That(bookmarks!.Roots.Single().Title).IsEqualTo("Money");
        await Assert.That(report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Header).Text).IsEqualTo("Money");
        await Assert.That(report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.TableOfContents).Text).StartsWith("Money").And.DoesNotContain("Money1");
        await Assert.That(report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Heading).Text).IsEqualTo("Money1");
    }

    [Test]
    public async Task FootnotesDirective_PrintsTheNotesSoFar()
    {
        const string Template = "# One\n\nA[^a] B[^b]\n\n:::footnotes\n:::\n\n:::pageBreak\n:::\n\n# Two\n\nC[^c] A again[^a]\n\n" +
            "[^a]: Alpha.\n[^b]: Beta.\n[^c]: Gamma.\n[^unused]: Never printed.\n";

        using var document = PdfDocument.Open(Render(Template));

        await Assert.That(document.GetPage(1).Text).IsEqualTo("OneA1 B21.Alpha.2.Beta.1 / 2");
        await Assert.That(document.GetPage(2).Text).IsEqualTo("TwoC3 A again13.Gamma.2 / 2");
        await Assert.That(LinkPages(document, 2)).IsEquivalentTo([2, 1], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ReferenceWithoutDefinition_StaysText()
    {
        using var document = PdfDocument.Open(Render("Text[^x] here.\n"));

        await Assert.That(document.GetPage(1).Text).Contains("Text[^x] here.", StringComparison.Ordinal);
    }

    [Test]
    public async Task FootnoteInACodeBlock_IsCode()
    {
        using var document = PdfDocument.Open(Render("```\n[^a]: not a note\n```\n\nText[^a]\n"));

        await Assert.That(document.GetPage(1).Text).Contains("[^a]: not a note", StringComparison.Ordinal);
        await Assert.That(document.GetPage(1).Text).Contains("Text[^a]", StringComparison.Ordinal);
    }

    [Test]
    public async Task Footnote_WithPlaceholders_BindsTheRecord()
    {
        var bytes = DocumentTemplate.Parse("Total[^t]\n\n[^t]: Source: {{ source }}.\n").Render(new { source = "NBB" });
        using var document = PdfDocument.Open(bytes);

        await Assert.That(document.GetPage(1).Text).Contains("Source: NBB.", StringComparison.Ordinal);
    }

    [Test]
    public async Task FootnoteReferencesInARow_AreSeparatedByAComma()
    {
        var report = await DocumentTemplate.Parse("# Title[^a][^b]\n\nText[^a][^b][^c]. More[^c] [^b].\n\n[^a]: A.\n[^b]: B.\n[^c]: C.\n")
            .LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Pages[0].Blocks[0].Text).IsEqualTo("Title1,2");
        await Assert.That(report.Pages[0].Blocks[1].Text).IsEqualTo("Text1,2,3. More3 2.");
    }

    private const string Pixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [Test]
    public async Task ImageTitle_IsInlineMarkdown_InTheCaption()
    {
        var template = DocumentTemplate.Parse(
            $"![Dot]({Pixel} \"Figure 1. A **bold** \\*dot\\*, from {{{{ source }}}}[^s]; see [the site](https://example.com) and `code`\")\n\n[^s]: The source.\n");
        var report = await template.LayoutAsync(new { source = "*NBB*" }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var caption = report.Pages[0].Blocks.First(block => block.Kind == LayoutBlockKind.Paragraph);
        await Assert.That(caption.Text).IsEqualTo("Figure 1. A bold *dot*, from *NBB*1; see the site and code");
        await Assert.That(caption.Runs.Single(run => run.Text.Contains("bold", StringComparison.Ordinal)).Bold).IsTrue();
        await Assert.That(report.Pages[0].Blocks.Select(block => block.Text)).Contains("1. The source.");
    }

    [Test]
    public async Task ImageTitle_OfAReference_IsInlineMarkdownToo()
    {
        var report = await DocumentTemplate.Parse($"![Dot][dot]\n\n[dot]: {Pixel} '1. An *italic* dot'\n")
            .LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph).Text).IsEqualTo("1. An italic dot");
    }

    [Test]
    public async Task LayoutReport_NamesTheTableOfContents()
    {
        var template = DocumentTemplate.Parse("# One\n\n:::toc\n:::\n\n## Two\n\nText[^a]\n\n[^a]: A note.\n");

        var report = await template.LayoutAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken);
        var json = report.ToJson();

        var toc = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.TableOfContents);
        var paragraph = report.Pages[0].Blocks.Single(block => block.Kind == LayoutBlockKind.Paragraph);
        await Assert.That(toc.Line).IsEqualTo(3);
        await Assert.That(toc.Text).IsEqualTo("Two 1");
        await Assert.That(paragraph.Text).IsEqualTo("Text1");
        await Assert.That(json).Contains("\"kind\": \"tableOfContents\"", StringComparison.Ordinal);
    }
}
