using System.Text.Json;
using System.Text.Json.Nodes;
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
        await AssertAllocatesAtMost(240_000, Invoice(), data.RootElement[0]);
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
        await AssertAllocatesAtMost(4_050_000, template, data.RootElement);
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
        await AssertAllocatesAtMost(82_200_000, template, rows);
    }

    /// <summary>The template keeps its parsed fonts, and every thread its buffers: neither may leak from one render to another.</summary>
    [Test]
    public async Task ParallelRendersGiveTheSameBytesAsOneAlone()
    {
        var batch = JsonNode.Parse(await File.ReadAllTextAsync(ExamplePath("invoices", "data", "invoices.batch.json")))!.AsArray();
        var inputs = Enumerable.Range(0, 24).Select(i =>
        {
            var record = batch[i % batch.Count]!.DeepClone();
            record["customer"]!["name"] = $"{(char)('A' + i)} {new string((char)('a' + i), i + 1)} BV";
            return JsonSerializer.SerializeToElement(record);
        }).ToArray();
        var alone = inputs.Select(input => Invoice().Render(input)).ToArray();

        // A template that hasn't rendered yet, so the threads also meet while its fonts are parsed.
        var template = Invoice();
        var together = new byte[inputs.Length][];
        using var start = new Barrier(inputs.Length);
        await Task.WhenAll(inputs.Select((input, i) => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                for (var round = 0; round < 3; round++)
                {
                    var pdf = template.Render(input);
                    together[i] = round == 0 || pdf.AsSpan().SequenceEqual(together[i]) ? pdf : [];
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)));

        await Assert.That(alone.Select(Convert.ToHexString).Distinct(StringComparer.Ordinal).Count()).IsEqualTo(inputs.Length);
        for (var i = 0; i < inputs.Length; i++)
        {
            await Assert.That(together[i].AsSpan().SequenceEqual(alone[i])).IsTrue().Because($"record {i} must render as it does alone");
        }
    }

    private static DocumentTemplate Invoice() => DocumentTemplate.Load(
        ExamplePath("invoices", "templates", "invoice.md"),
        new TemplateOptions
        {
            Assets = new DirectoryAssetProvider(ExamplePath("invoices"), ExamplePath("invoices", "templates"))
        });

    // The first render doesn't count: it also fills what the template and the runtime keep. The lowest of the next ones does: a
    // garbage collection, also one that a test on another thread causes, can empty the buffers the runtime keeps, and the render
    // after it allocates them again. That only adds, so a render that really allocates more is over the limit every time.
    private static async Task AssertAllocatesAtMost(long limit, DocumentTemplate template, JsonElement record)
    {
        template.Render(record);
        var allocated = long.MaxValue;
        for (var attempt = 0; attempt < 10 && allocated > limit; attempt++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            template.Render(record);
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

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
