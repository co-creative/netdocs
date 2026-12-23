using Net.Code.Pdf.Templating;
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
}
