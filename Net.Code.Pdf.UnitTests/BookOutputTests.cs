using Net.Code.Pdf.Templating;
using UglyToad.PdfPig;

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
}
