using Net.Code.Pdf.Services;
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
