using Net.Code.Pdf.Models;
using Net.Code.Pdf.Services;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.UnitTests;

public class PdfOperationsIntegrationTests
{
    [Test]
    public async Task Merge_MultipleDocuments_ProducesCombinedPageCount()
    {
        using var scope = new TempDirectory();

        var first = Path.Combine(scope.Path, "first.pdf");
        var second = Path.Combine(scope.Path, "second.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");

        CreatePdf(first, 2);
        CreatePdf(second, 3);

        var service = new PdfMergeService();
        service.Merge([first, second], output, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(File.Exists(output)).IsTrue();

        using var merged = PdfDocument.Open(output);
        await Assert.That(merged.NumberOfPages).IsEqualTo(5);
    }

    [Test]
    public async Task Merge_InvalidInput_LeavesNoOutputBehind()
    {
        using var scope = new TempDirectory();

        var first = Path.Combine(scope.Path, "first.pdf");
        var corrupt = Path.Combine(scope.Path, "corrupt.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");

        CreatePdf(first, 2);
        File.WriteAllText(corrupt, "this is not a PDF");

        var service = new PdfMergeService();

        Assert.Throws<Exception>(() => service.Merge([first, corrupt], output, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(File.Exists(output)).IsFalse();
        await Assert.That(Directory.GetFiles(scope.Path).Order(StringComparer.OrdinalIgnoreCase)).IsEquivalentTo([corrupt, first], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Merge_InvalidInput_KeepsExistingOutputIntact()
    {
        using var scope = new TempDirectory();

        var first = Path.Combine(scope.Path, "first.pdf");
        var corrupt = Path.Combine(scope.Path, "corrupt.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");

        CreatePdf(first, 2);
        File.WriteAllText(corrupt, "this is not a PDF");
        CreatePdf(output, 3);
        var original = File.ReadAllBytes(output);

        var service = new PdfMergeService();

        Assert.Throws<Exception>(() => service.Merge([first, corrupt], output, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(File.ReadAllBytes(output)).IsEquivalentTo(original, CollectionOrdering.Matching);
        await Assert.That(Directory.GetFiles(scope.Path).Length).IsEqualTo(3);
    }

    [Test]
    public async Task Merge_ExistingOutput_IsReplaced()
    {
        using var scope = new TempDirectory();

        var first = Path.Combine(scope.Path, "first.pdf");
        var second = Path.Combine(scope.Path, "second.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");

        CreatePdf(first, 1);
        CreatePdf(second, 1);
        CreatePdf(output, 5);

        new PdfMergeService().Merge([first, second], output, force: true, TestContext.Current!.Execution.CancellationToken);

        using (var merged = PdfDocument.Open(output))
        {
            await Assert.That(merged.NumberOfPages).IsEqualTo(2);
        }

        await Assert.That(Directory.GetFiles(scope.Path).Length).IsEqualTo(3);
    }

    [Test]
    public async Task Merge_InvalidInputWithExistingOutput_KeepsItAndLeavesNoTemporaryFile()
    {
        using var scope = new TempDirectory();

        var first = Path.Combine(scope.Path, "first.pdf");
        var corrupt = Path.Combine(scope.Path, "corrupt.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");
        CreatePdf(first, 2);
        File.WriteAllText(corrupt, "this is not a PDF");
        CreatePdf(output, 4);
        var original = File.ReadAllBytes(output);

        Assert.Throws<Exception>(() => new PdfMergeService().Merge([first, corrupt], output, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(File.ReadAllBytes(output)).IsEquivalentTo(original, CollectionOrdering.Matching);
        await Assert.That(Directory.GetFiles(scope.Path).Length).IsEqualTo(3);
    }

    [Test]
    public async Task Split_FailingLaterOutput_WritesNoPartAndKeepsExistingOutputs()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 4);
        var existing = Path.Combine(scope.Path, "out.1.pdf");
        CreatePdf(existing, 7);
        var original = File.ReadAllBytes(existing);

        // The second output's directory can't be created: a file is in the way.
        var blocker = Path.Combine(scope.Path, "blocked");
        File.WriteAllText(blocker, "not a directory");
        var outputs = new[] { existing, Path.Combine(blocker, "out.2.pdf") };

        Assert.Throws<IOException>(() => new PdfSplitService().Split(input, [new PageRange(1, 2), new PageRange(3, 4)], outputs, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(File.ReadAllBytes(existing)).IsEquivalentTo(original, CollectionOrdering.Matching);
        await Assert.That(Directory.GetFiles(scope.Path).Order(StringComparer.OrdinalIgnoreCase)).IsEquivalentTo(new[] { blocker, input, existing }.Order(StringComparer.OrdinalIgnoreCase), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Split_OverExistingOutputs_ReplacesThemAndLeavesNoTemporaryFiles()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 3);
        var outputs = new[] { Path.Combine(scope.Path, "out.1.pdf"), Path.Combine(scope.Path, "out.2.pdf") };
        CreatePdf(outputs[0], 9);

        new PdfSplitService().Split(input, [new PageRange(1, 1), new PageRange(2, 3)], outputs, force: true, TestContext.Current!.Execution.CancellationToken);

        using (var first = PdfDocument.Open(outputs[0]))
        {
            await Assert.That(first.NumberOfPages).IsEqualTo(1);
        }

        await Assert.That(Directory.GetFiles(scope.Path).Length).IsEqualTo(3);
    }

    [Test]
    public async Task Split_OverAnExistingOutputWithoutForce_FailsAndKeepsIt()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 3);
        var outputs = new[] { Path.Combine(scope.Path, "out.1.pdf"), Path.Combine(scope.Path, "out.2.pdf") };
        File.WriteAllText(outputs[0], "other");

        Assert.ThrowsExactly<IOException>(() => new PdfSplitService().Split(input, [new PageRange(1, 1), new PageRange(2, 3)], outputs, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(File.ReadAllText(outputs[0])).IsEqualTo("other");
        await Assert.That(File.Exists(outputs[1])).IsFalse();
        await Assert.That(Directory.GetFiles(scope.Path).Length).IsEqualTo(2);
    }

    [Test]
    public async Task Merge_OverAnExistingOutputWithoutForce_FailsAndKeepsIt()
    {
        using var scope = new TempDirectory();

        var first = Path.Combine(scope.Path, "first.pdf");
        var second = Path.Combine(scope.Path, "second.pdf");
        var output = Path.Combine(scope.Path, "merged.pdf");
        CreatePdf(first, 1);
        CreatePdf(second, 1);
        File.WriteAllText(output, "other");

        Assert.ThrowsExactly<IOException>(() => new PdfMergeService().Merge([first, second], output, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(File.ReadAllText(output)).IsEqualTo("other");
        await Assert.That(Directory.GetFiles(scope.Path).Length).IsEqualTo(3);
    }

    [Test]
    public async Task Split_Cancelled_ThrowsAndWritesNothing()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 3);
        var outputs = new[] { Path.Combine(scope.Path, "new", "out.1.pdf"), Path.Combine(scope.Path, "new", "out.2.pdf") };

        Assert.Throws<OperationCanceledException>(() => new PdfSplitService().Split(
            input,
            [new PageRange(1, 1), new PageRange(2, 3)],
            outputs,
            cancellationToken: new CancellationToken(canceled: true)));

        await Assert.That(Directory.GetFileSystemEntries(scope.Path)).IsEquivalentTo([input], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Split_MultipleRanges_ProducesOneOutputPerRange()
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
        var written = service.Split(input, ranges, outputs, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(written.Count).IsEqualTo(2);

        using var first = PdfDocument.Open(outputs[0]);
        using var second = PdfDocument.Open(outputs[1]);

        await Assert.That(first.NumberOfPages).IsEqualTo(2);
        await Assert.That(second.NumberOfPages).IsEqualTo(3);
    }

    [Test]
    public async Task Split_OpenEndedRanges_ResolvesAgainstDocumentEnd()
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
        var written = service.Split(input, ranges, outputs, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(written.Count).IsEqualTo(2);

        using var first = PdfDocument.Open(outputs[0]);
        using var second = PdfDocument.Open(outputs[1]);

        await Assert.That(first.NumberOfPages).IsEqualTo(2);
        await Assert.That(second.NumberOfPages).IsEqualTo(3);
    }

    [Test]
    public void Split_OutOfBoundsRange_Throws()
    {
        using var scope = new TempDirectory();

        var input = Path.Combine(scope.Path, "input.pdf");
        CreatePdf(input, 2);

        var service = new PdfSplitService();

        Assert.ThrowsExactly<ArgumentException>(() => service.Split(
                input,
                [new PageRange(1, 3)],
                [Path.Combine(scope.Path, "out.pdf")], cancellationToken: TestContext.Current!.Execution.CancellationToken));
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
