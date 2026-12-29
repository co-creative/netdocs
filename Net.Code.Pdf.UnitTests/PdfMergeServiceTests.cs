using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Services;
using Net.Code.Pdf.Templating;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.UnitTests;

public sealed class PdfMergeServiceTests
{
    [Test]
    public async Task Merge_CopiesEveryPageInOrder()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 2, width: 200);
        var second = CreatePdf(scope, "second.pdf", 1, width: 300);
        var output = Path.Combine(scope.Path, "merged.pdf");

        new PdfMergeService().Merge([first, second], output, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        using var merged = PdfDocument.Open(output);
        await Assert.That(merged.GetPages().Select(page => page.Width)).IsEquivalentTo([200d, 200d, 300d], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Merge_CancelledBetweenPages_StopsAtTheNextPageAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 3, width: 200);
        var second = CreatePdf(scope, "second.pdf", 3, width: 200);
        var output = Path.Combine(scope.Path, "merged.pdf");
        using var cancellation = new CancellationTokenSource();
        var copied = 0;
        var service = new PdfMergeService(pageCopied: () =>
        {
            copied++;
            cancellation.Cancel();
        });

        Assert.Throws<OperationCanceledException>(() => service.Merge([first, second], output, cancellationToken: cancellation.Token));

        await Assert.That(copied).IsEqualTo(1);
        await Assert.That(Directory.GetFiles(scope.Path).Select(Path.GetFileName).Order()).IsEquivalentTo(new string?[] { "first.pdf", "second.pdf" }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Merge_WritesWhatTheInputsShareOnce()
    {
        using var scope = new TempDirectory();
        var assets = new InMemoryAssetProvider(new Dictionary<string, byte[]>
        {
            ["logo.png"] = TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * 30),
            ["Lato.ttf"] = LatoRegular(),
        });
        var template = DocumentTemplate.Parse(
            "---\nfonts:\n  Lato:\n    regular: Lato.ttf\ntheme:\n  fontName: Lato\n---\n:::image path=\"logo.png\" width=2\n:::\n\nDear {{ name }}",
            new TemplateOptions { Name = "letter.md", Assets = assets });

        // "amy" and "may" need the same characters of the font; the first letter is merged twice.
        var inputs = new[] { "amy", "may", "amy" }.Select((name, index) =>
        {
            var path = Path.Combine(scope.Path, $"{index}.pdf");
            File.WriteAllBytes(path, template.Render(new { name }));
            return path;
        }).ToArray();
        var output = Path.Combine(scope.Path, "merged.pdf");

        new PdfMergeService().Merge(inputs, output, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var bytes = File.ReadAllBytes(output);
        var text = Encoding.Latin1.GetString(bytes);
        await Assert.That(Regex.Count(text, @"/Subtype\s*/Image")).IsEqualTo(1);
        await Assert.That(Regex.Count(text, "/FontFile2")).IsEqualTo(1);
        using var merged = PdfDocument.Open(bytes);
        await Assert.That(merged.GetPages().Select(page => page.Text.Trim()[..8])).IsEquivalentTo(["Dear amy", "Dear may", "Dear amy"], CollectionOrdering.Matching);
    }

    private static byte[] LatoRegular()
    {
        using var stream = typeof(PdfMergeServiceTests).Assembly.GetManifestResourceStream("Net.Code.Pdf.UnitTests.Resources.fonts.Lato-Regular.ttf")!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string CreatePdf(TempDirectory scope, string fileName, int pages, double width)
    {
        var path = Path.Combine(scope.Path, fileName);
        using var builder = new PdfDocumentBuilder();
        for (var i = 0; i < pages; i++)
        {
            builder.AddPage(width, 200);
        }

        File.WriteAllBytes(path, builder.Build());
        return path;
    }
}
