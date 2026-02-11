using Net.Code.Pdf.Models;
using Net.Code.Pdf.Services;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.UnitTests;

public class PdfOperationsIntegrationTests
{
    [Fact]
    public void Merge_MultipleDocuments_ProducesCombinedPageCount()
    {
        using var scope = new TempDirectory();

        var first = Path.Combine(scope.Path, "first.pdf");
        var second = Path.Combine(scope.Path, "second.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");

        CreatePdf(first, 2);
        CreatePdf(second, 3);

        var service = new PdfMergeService();
        service.Merge([first, second], output);

        Assert.True(File.Exists(output));

        using var merged = PdfDocument.Open(output);
        Assert.Equal(5, merged.NumberOfPages);
    }

    [Fact]
    public void Split_MultipleRanges_ProducesOneOutputPerRange()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 5);

        var outputs = new[]
        {
            Path.Combine(scope.Path, "out.1.pdf"),
            Path.Combine(scope.Path, "out.2.pdf")
        };

        var ranges = new[]
        {
            new PageRange(1, 2),
            new PageRange(3, 5)
        };

        var service = new PdfSplitService();
        var written = service.Split(input, ranges, outputs);

        Assert.Equal(2, written.Count);

        using var first = PdfDocument.Open(outputs[0]);
        using var second = PdfDocument.Open(outputs[1]);

        Assert.Equal(2, first.NumberOfPages);
        Assert.Equal(3, second.NumberOfPages);
    }

    [Fact]
    public void Split_OpenEndedRanges_ResolvesAgainstDocumentEnd()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 5);

        var outputs = new[]
        {
            Path.Combine(scope.Path, "open.1.pdf"),
            Path.Combine(scope.Path, "open.2.pdf")
        };

        var ranges = new[]
        {
            new PageRange(1, 2),
            new PageRange(3, int.MaxValue)
        };

        var service = new PdfSplitService();
        var written = service.Split(input, ranges, outputs);

        Assert.Equal(2, written.Count);

        using var first = PdfDocument.Open(outputs[0]);
        using var second = PdfDocument.Open(outputs[1]);

        Assert.Equal(2, first.NumberOfPages);
        Assert.Equal(3, second.NumberOfPages);
    }

    [Fact]
    public void Split_OutOfBoundsRange_Throws()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 2);

        var service = new PdfSplitService();

        Assert.Throws<ArgumentException>(
            () => service.Split(
                input,
                [new PageRange(1, 3)],
                [Path.Combine(scope.Path, "out.pdf")]));
    }

    private static void CreatePdf(string path, int pages)
    {
        using var builder = new PdfDocumentBuilder();

        for (var i = 0; i < pages; i++)
        {
            builder.AddPage(200, 200);
        }

        var bytes = builder.Build();
        File.WriteAllBytes(path, bytes);
    }
}
