using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Models;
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

    private const string Linked =
        "[the web](https://example.org), [next](#two)\n\n:::pageBreak\n:::\n\n# Two {#two}\n\n[last](#three)\n\n:::pageBreak\n:::\n\n# Three {#three}\n\n[back](#two)\n";

    [Test]
    public async Task Merge_KeepsLinks_ToThePagesOfTheirOwnDocument()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "linked.pdf");
        File.WriteAllBytes(input, DocumentTemplate.Parse(Linked).Render(new { }));
        var output = Path.Combine(scope.Path, "merged.pdf");

        new PdfMergeService().Merge([input, input], output, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(Links(output)).IsEquivalentTo(
            ["1: https://example.org", "1: page 2", "2: page 3", "3: page 2", "4: https://example.org", "4: page 5", "5: page 6", "6: page 5"],
            CollectionOrdering.Matching);
        await Assert.That(PageObjects(output)).IsEqualTo(6);
        using var source = PdfDocument.Open(input);
        using var merged = PdfDocument.Open(output);
        await Assert.That(merged.GetPage(4).GetAnnotations().Select(link => link.Rectangle.ToString()))
            .IsEquivalentTo(source.GetPage(1).GetAnnotations().Select(link => link.Rectangle.ToString()));
    }

    [Test]
    public async Task Split_KeepsLinksInThePart_AndNothingOfTheOtherPages()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "linked.pdf");
        File.WriteAllBytes(input, DocumentTemplate.Parse(Linked).Render(new { }));
        string[] outputs = [Path.Combine(scope.Path, "a.pdf"), Path.Combine(scope.Path, "b.pdf")];

        new PdfSplitService().Split(input, [new PageRange(1, 1), new PageRange(2, 3)], outputs, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        await Assert.That(Links(outputs[0])).IsEquivalentTo(["1: https://example.org"]);
        await Assert.That(Links(outputs[1])).IsEquivalentTo(["1: page 2", "2: page 1"], CollectionOrdering.Matching);
        await Assert.That(PageObjects(outputs[0])).IsEqualTo(1);
        await Assert.That(PageObjects(outputs[1])).IsEqualTo(2);
    }

    [Test]
    public async Task Merge_PagesThatShareTheirContent()
    {
        // Two equal page objects, as a document has that shows the same page twice.
        using var scope = new TempDirectory();
        string[] objects =
        [
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Count 2/Kids[3 0 R 4 0 R]/MediaBox[0 0 200 200]>>",
            "<</Type/Page/Parent 2 0 R/Resources<<>>/Contents 5 0 R>>",
            "<</Type/Page/Parent 2 0 R/Resources<<>>/Contents 5 0 R>>",
            "<</Length 16>>stream\n10 10 50 50 re f\nendstream",
        ];
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append("xref\n0 6\n0000000000 65535 f \n");
        offsets.ForEach(offset => pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n"));
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer<</Size 6/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");
        var input = Path.Combine(scope.Path, "shared.pdf");
        File.WriteAllText(input, pdf.ToString(), Encoding.Latin1);
        var output = Path.Combine(scope.Path, "merged.pdf");

        new PdfMergeService().Merge([input, input], output, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        using var merged = PdfDocument.Open(output);
        await Assert.That(merged.GetPages().Count(page => page.Paths.Count == 1)).IsEqualTo(4);
    }

    // "page: target" for every link, in page order.
    private static string[] Links(string path)
    {
        using var document = PdfDocument.Open(path);
        return [.. document.GetPages().SelectMany(page => page.GetAnnotations().Select(annotation => annotation.Action switch
        {
            UglyToad.PdfPig.Actions.GoToAction goTo => $"{page.Number}: page {goTo.Destination.PageNumber}",
            UglyToad.PdfPig.Actions.UriAction uri => $"{page.Number}: {uri.Uri}",
            _ => $"{page.Number}: ?",
        }))];
    }

    private static int PageObjects(string path) => Regex.Count(Encoding.Latin1.GetString(File.ReadAllBytes(path)), @"/Type\s*/Page\b");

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
