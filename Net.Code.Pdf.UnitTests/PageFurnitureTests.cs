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

    [Theory]
    [InlineData("", new[] { true, false, false })]
    [InlineData(" pages=this", new[] { true, false, false })]
    [InlineData(" pages=all", new[] { true, true, true })]
    [InlineData(" pages=following", new[] { false, true, true })]
    public void PositionedParagraph_IsOnThePagesItNames(string pages, bool[] expected)
    {
        var pagesText = PageTexts($":::paragraph left=12 top=1 width=6{pages}\nLetterhead\n:::\n\n{ThreePages}");

        Assert.Equal(expected, pagesText.Select(text => text.Contains("Letterhead", StringComparison.Ordinal)));
    }

    [Fact]
    public void Repeated_FromTheMiddle_StartsOnItsPage()
    {
        var pagesText = PageTexts("Page one\n\n:::pageBreak\n:::\n\n:::paragraph left=12 top=1 width=6 pages=all\nContinued\n:::\n\nPage two\n\n:::pageBreak\n:::\n\nPage three\n");

        Assert.Equal([false, true, true], pagesText.Select(text => text.Contains("Continued", StringComparison.Ordinal)));
    }

    [Fact]
    public void PositionedImage_WithPagesAll_IsOnEveryPage()
    {
        var png = "data:image/png;base64," + Convert.ToBase64String(TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * 30));
        var template = DocumentTemplate.Parse($":::image path=\"{{{{ logo }}}}\" left=1 top=1 width=2 pages=all alt=Logo\n:::\n\n{ThreePages}");

        using var document = PdfDocument.Open(template.Render(new { logo = png }));

        Assert.All(document.GetPages(), page => Assert.Single(page.GetImages()));
    }

    [Fact]
    public void Repeated_InATaggedPdf_RendersWithTheCopiesAsArtifacts()
    {
        var pagesText = PageTexts(
            $":::paragraph left=12 top=1 width=6 pages=all\nLetterhead\n:::\n\n{ThreePages}",
            settings: new RenderSettings { Tagged = true });

        Assert.All(pagesText, text => Assert.Contains("Letterhead", text, StringComparison.Ordinal));
    }

    [Fact]
    public void Pages_WithoutAPosition_FailsParsing()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("Intro\n\n:::paragraph pages=all\nText\n:::\n"));

        Assert.Contains("attribute 'pages' needs a fixed position", exception.Message, StringComparison.Ordinal);
        Assert.Equal(3, exception.Line);
    }

    [Fact]
    public void Pages_UnknownValue_FailsParsing()
    {
        var exception = Assert.Throws<DocumentTemplateException>(
            () => DocumentTemplate.Parse("Intro\n\n:::paragraph left=1 top=1 pages=odd\nText\n:::\n"));

        Assert.Contains("must be one of this, all, following, not 'odd'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FirstPageFooterText_Empty_LeavesPageOneWithoutTheFooter()
    {
        var pagesText = PageTexts($"---\ntheme:\n  footerText: Northwind\n  firstPageFooterText: \"\"\n---\n{ThreePages}");

        Assert.Equal([false, true, true], pagesText.Select(text => text.Contains("Northwind", StringComparison.Ordinal)));
    }

    [Fact]
    public void FirstPageHeaderText_ReplacesTheHeaderOnPageOne()
    {
        var pagesText = PageTexts($"---\ntheme:\n  headerText: Running head\n  firstPageHeaderText: Cover head\n---\n{ThreePages}");

        Assert.Contains("Cover head", pagesText[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Running head", pagesText[0], StringComparison.Ordinal);
        Assert.All(pagesText.Skip(1), text => Assert.Contains("Running head", text, StringComparison.Ordinal));
    }

    [Fact]
    public void FirstPageHeaderText_Taller_KeepsTheSameBodyOnEveryPage()
    {
        var bytes = DocumentTemplate.Parse($"---\ntheme:\n  firstPageHeaderText: \"Line one\\nLine two\\nLine three\"\n---\n{ThreePages}").Render(new { });
        using var document = PdfDocument.Open(bytes);

        var tops = document.GetPages()
            .Select(page => page.Letters.Where(letter => letter.Value == "P").Max(letter => letter.StartBaseLine.Y))
            .ToArray();
        Assert.All(tops, top => Assert.Equal(tops[0], top, 3));
    }
}
