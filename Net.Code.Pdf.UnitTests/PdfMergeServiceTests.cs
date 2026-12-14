using Net.Code.Pdf.Services;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.UnitTests;

public sealed class PdfMergeServiceTests
{
    [Fact]
    public void Merge_CopiesEveryPageInOrder()
    {
        using var scope = new TempDirectory();
        var first = CreatePdf(scope, "first.pdf", 2, width: 200);
        var second = CreatePdf(scope, "second.pdf", 1, width: 300);
        var output = Path.Combine(scope.Path, "merged.pdf");

        new PdfMergeService().Merge([first, second], output, cancellationToken: TestContext.Current.CancellationToken);

        using var merged = PdfDocument.Open(output);
        Assert.Equal([200d, 200d, 300d], merged.GetPages().Select(page => page.Width));
    }

    [Fact]
    public void Merge_CancelledBetweenPages_StopsAtTheNextPageAndWritesNothing()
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

        Assert.ThrowsAny<OperationCanceledException>(
            () => service.Merge([first, second], output, cancellationToken: cancellation.Token));

        Assert.Equal(1, copied);
        Assert.Equal(["first.pdf", "second.pdf"], Directory.GetFiles(scope.Path).Select(Path.GetFileName).Order());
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
