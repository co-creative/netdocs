using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary><c>pages=this|all|following</c> on positioned blocks, and the first page's own header and footer.</summary>
public sealed class PageFurnitureTests
{
    private const string ThreePages = "Page one\n\n:::pageBreak\n:::\n\nPage two\n\n:::pageBreak\n:::\n\nPage three\n";

    private static string[] PageTexts(string template, object? record = null, RenderSettings? settings = null)
    {
        var bytes = DocumentTemplate.Parse(template).Render(record ?? new { }, settings);
        using var document = PdfDocument.Open(bytes);
        return [.. document.GetPages().Select(page => page.Text)];
    }

    [Test]
    [Arguments("", new[] { true, false, false })]
    [Arguments(" pages=this", new[] { true, false, false })]
    [Arguments(" pages=all", new[] { true, true, true })]
    [Arguments(" pages=following", new[] { false, true, true })]
    public async Task PositionedParagraph_IsOnThePagesItNames(string pages, bool[] expected)
    {
        var pagesText = PageTexts($":::paragraph left=12 top=1 width=6{pages}\nLetterhead\n:::\n\n{ThreePages}");

        await Assert.That(pagesText.Select(text => text.Contains("Letterhead", StringComparison.Ordinal))).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Repeated_FromTheMiddle_StartsOnItsPage()
    {
        var pagesText = PageTexts("Page one\n\n:::pageBreak\n:::\n\n:::paragraph left=12 top=1 width=6 pages=all\nContinued\n:::\n\nPage two\n\n:::pageBreak\n:::\n\nPage three\n");

        await Assert.That(pagesText.Select(text => text.Contains("Continued", StringComparison.Ordinal))).IsEquivalentTo([false, true, true], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PositionedImage_WithPagesAll_IsOnEveryPage()
    {
        var png = "data:image/png;base64," + Convert.ToBase64String(TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * 30));
        var template = DocumentTemplate.Parse($":::image path=\"{{{{ logo }}}}\" left=1 top=1 width=2 pages=all alt=Logo\n:::\n\n{ThreePages}");

        using var document = PdfDocument.Open(template.Render(new { logo = png }));

        foreach (var page in document.GetPages())
        {
            await Assert.That(page.GetImages()).HasSingleItem();
        }
    }

    [Test]
    public async Task Repeated_InATaggedPdf_RendersWithTheCopiesAsArtifacts()
    {
        var pagesText = PageTexts(
            $":::paragraph left=12 top=1 width=6 pages=all\nLetterhead\n:::\n\n{ThreePages}",
            settings: new RenderSettings { Tagged = true });

        foreach (var text in pagesText)
        {
            await Assert.That(text).Contains("Letterhead", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task Pages_WithoutAPosition_FailsParsing()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\n:::paragraph pages=all\nText\n:::\n"));

        await Assert.That(exception.Message).Contains("attribute 'pages' needs a fixed position", StringComparison.Ordinal);
        await Assert.That(exception.Line).IsEqualTo(3);
    }

    [Test]
    public async Task Pages_UnknownValue_FailsParsing()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse("Intro\n\n:::paragraph left=1 top=1 pages=odd\nText\n:::\n"));

        await Assert.That(exception.Message).Contains("must be one of this, all, following, not 'odd'", StringComparison.Ordinal);
    }

    [Test]
    public async Task FirstPageFooterText_Empty_LeavesPageOneWithoutTheFooter()
    {
        var pagesText = PageTexts($"---\ntheme:\n  footerText: Northwind\n  firstPageFooterText: \"\"\n---\n{ThreePages}");

        await Assert.That(pagesText.Select(text => text.Contains("Northwind", StringComparison.Ordinal))).IsEquivalentTo([false, true, true], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FirstPageHeaderText_ReplacesTheHeaderOnPageOne()
    {
        var pagesText = PageTexts($"---\ntheme:\n  headerText: Running head\n  firstPageHeaderText: Cover head\n---\n{ThreePages}");

        await Assert.That(pagesText[0]).Contains("Cover head", StringComparison.Ordinal);
        await Assert.That(pagesText[0]).DoesNotContain("Running head", StringComparison.Ordinal);
        foreach (var text in pagesText.Skip(1))
        {
            await Assert.That(text).Contains("Running head", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task FirstPageHeaderText_Taller_KeepsTheSameBodyOnEveryPage()
    {
        var bytes = DocumentTemplate.Parse($"---\ntheme:\n  firstPageHeaderText: \"Line one\\nLine two\\nLine three\"\n---\n{ThreePages}").Render(new { });
        using var document = PdfDocument.Open(bytes);

        var tops = document.GetPages()
            .Select(page => page.Letters.Where(letter => letter.Value == "P").Max(letter => letter.StartBaseLine.Y))
            .ToArray();
        foreach (var top in tops)
        {
            await Assert.That(Math.Round(top, 3)).IsEqualTo(Math.Round(tops[0], 3));
        }
    }
}
