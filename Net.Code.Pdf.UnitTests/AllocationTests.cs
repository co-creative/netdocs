using System.Text.Json;
using Net.Code.Pdf.Templating;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// What a render allocates decides how many documents a server renders, because the garbage collector stops every thread. The
/// limits are 10% above the number at the time: lower one after a gain, and raise one only for a reason. The documents are
/// those of <c>tools/measure-memory/throughput.cs</c>, which measures the speed.
/// </summary>
public sealed class AllocationTests
{
    private const string Sentence = "The quick brown fox jumps over the lazy dog while the invoice waits for its **approval** and payment. ";

    [Test]
    public async Task InvoiceStaysWithinItsLimit()
    {
        using var data = JsonDocument.Parse(await File.ReadAllTextAsync(ExamplePath("invoices", "data", "invoices.batch.json")));
        await AssertAllocatesAtMost(942_000, Invoice(), data.RootElement[0]);
    }

    [Test]
    public async Task ReportStaysWithinItsLimit()
    {
        var template = DocumentTemplate.Parse(
            "---\ndocumentTitle: Report\ntheme:\n  footerText: Report\n  pageNumberText: \"{page} of {pages}\"\n---\n:::toc levels=2\n:::\n\n" +
            string.Concat(Enumerable.Range(1, 20).Select(chapter =>
                $"# Chapter {chapter}\n\n" + string.Concat(Enumerable.Range(1, 5).Select(i => $"{i}: {string.Concat(Enumerable.Repeat(Sentence, 5))}\n\n")) +
                "- one\n- two\n- three\n\n| Subject | Value |\n|---|---:|\n" + string.Concat(Enumerable.Range(1, 10).Select(i => $"| Row {i} | {i * chapter} |\n")) + "\n")));
        using var data = JsonDocument.Parse("{}");
        await AssertAllocatesAtMost(11_100_000, template, data.RootElement);
    }

    [Test]
    public async Task TableStaysWithinItsLimit()
    {
        var template = DocumentTemplate.Parse(
            "---\ndocumentTitle: Rows\n---\n:::table rowsFrom=\"rows\"\n| Date | Description | Quantity | Amount |\n|---|---|---:|---:|\n" +
            "| {{ date }} | {{ text }} | {{ quantity }} | {{ amount | number:2 }} |\n:::\n");
        var rows = JsonSerializer.SerializeToElement(new
        {
            rows = Enumerable.Range(1, 10_000).Select(i => new { date = "2026-12-28", text = $"Consulting and support, item {i}", quantity = (i % 9) + 1, amount = i * 1.25m })
        });
        await AssertAllocatesAtMost(313_000_000, template, rows);
    }

    private static DocumentTemplate Invoice() => DocumentTemplate.Load(
        ExamplePath("invoices", "templates", "invoice.md"),
        new TemplateOptions
        {
            Assets = new DirectoryAssetProvider(ExamplePath("invoices"), ExamplePath("invoices", "templates"))
        });

    // The second render counts: the first one also fills what the template and the runtime keep.
    private static async Task AssertAllocatesAtMost(long limit, DocumentTemplate template, JsonElement record)
    {
        template.Render(record);
        var before = GC.GetAllocatedBytesForCurrentThread();
        template.Render(record);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsLessThanOrEqualTo(limit).Because($"the render allocated {allocated:N0} bytes and its limit is {limit:N0}");
    }

    private static string ExamplePath(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Net.Code.Pdf.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine([directory!.FullName, "example", .. parts]);
    }
}
