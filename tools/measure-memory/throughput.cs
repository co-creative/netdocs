// Measures how many documents a server can render: a small invoice, a report of about 20 pages and a table of 10,000 rows,
// on 1, 4 and half of the processors, and on all of them (under a minute):
//
//   dotnet run -c Release tools/measure-memory/throughput.cs
//   DOTNET_gcServer=1 dotnet run -c Release tools/measure-memory/throughput.cs      the collector ASP.NET Core uses
//   dotnet run -c Release tools/measure-memory/throughput.cs -- invoice                 only the documents named
//
// "docs/s" is for all threads together and "scaling" compares it with one thread. "gen0/1/2" are collections per 100
// documents, "pause" is the share of the time in which the collector stopped every thread, and "peak MB" is the largest heap
// a sampler saw. Close other programs first; the numbers of two runs differ by some percent.
#:project ../../Net.Code.Pdf.Templating/Net.Code.Pdf.Templating.csproj
#:property PublishAot=false
#:property TreatWarningsAsErrors=false
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text.Json;
using Net.Code.Pdf.Templating;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var root = Directory.GetCurrentDirectory();
if (!File.Exists(Path.Combine(root, "Net.Code.Pdf.slnx")))
{
    Console.Error.WriteLine("Run this from the root of the repository.");
    return 1;
}

var invoice = DocumentTemplate.Load(
    Path.Combine(root, "example", "invoices", "templates", "invoice.md"),
    new TemplateOptions { Assets = new DirectoryAssetProvider(Path.Combine(root, "example", "invoices"), Path.Combine(root, "example", "invoices", "templates")) });
var invoiceData = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "example", "invoices", "data", "invoices.batch.json"))).RootElement[0];

const string sentence = "The quick brown fox jumps over the lazy dog while the invoice waits for its **approval** and payment. ";
var report = DocumentTemplate.Parse(
    "---\ndocumentTitle: Report\ntheme:\n  footerText: Report\n  pageNumberText: \"{page} of {pages}\"\n---\n:::toc levels=2\n:::\n\n" +
    string.Concat(Enumerable.Range(1, 20).Select(chapter =>
        $"# Chapter {chapter}\n\n" + string.Concat(Enumerable.Range(1, 5).Select(i => $"{i}: {string.Concat(Enumerable.Repeat(sentence, 5))}\n\n")) +
        "- one\n- two\n- three\n\n| Subject | Value |\n|---|---:|\n" + string.Concat(Enumerable.Range(1, 10).Select(i => $"| Row {i} | {i * chapter} |\n")) + "\n")));

var table = DocumentTemplate.Parse(
    "---\ndocumentTitle: Rows\n---\n:::table rowsFrom=\"rows\"\n| Date | Description | Quantity | Amount |\n|---|---|---:|---:|\n" +
    "| {{ date }} | {{ text }} | {{ quantity }} | {{ amount | number:2 }} |\n:::\n");
var rows = JsonSerializer.SerializeToElement(new
{
    rows = Enumerable.Range(1, 10_000).Select(i => new { date = "2026-12-28", text = $"Consulting and support, item {i}", quantity = (i % 9) + 1, amount = i * 1.25m })
});

var processors = Environment.ProcessorCount;
Console.WriteLine($"{processors} processors, {(GCSettings.IsServerGC ? "server" : "workstation")} collector, .NET {Environment.Version}");
Console.WriteLine($"{"document",-10}{"pages",6}{"threads",8}{"docs/s",10}{"scaling",9}{"MB/doc",8}{"gen0",8}{"gen1",7}{"gen2",7}{"pause",7}{"peak MB",9}");
foreach (var (name, template, record) in new[] { ("invoice", invoice, invoiceData), ("report", report, JsonDocument.Parse("{}").RootElement), ("table", table, rows) }.Where(document => args.Length == 0 || args.Contains(document.Item1)))
{
    var pages = template.LayoutAsync(record).GetAwaiter().GetResult().Pages.Count;
    Measure(template, record, processors / 2, 1.5);
    Measure(template, record, 1, 1);
    double single = 0;
    foreach (var threads in new[] { 1, 4, processors / 2, processors }.Distinct())
    {
        var run = Measure(template, record, threads, 3);
        single = single == 0 ? run.PerSecond : single;
        Console.WriteLine($"{name,-10}{pages,6}{threads,8}{run.PerSecond,10:0.0}{run.PerSecond / single,9:0.0}{run.Megabytes,8:0.00}{run.Gen0,8:0.0}{run.Gen1,7:0.0}{run.Gen2,7:0.0}{run.Pause,7:0%}{run.Peak,9:0}");
    }
}

return 0;

static Result Measure(DocumentTemplate template, JsonElement record, int threads, double seconds)
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    long documents = 0, peak = 0;
    var (allocated, gen0, gen1, gen2, pause) = (GC.GetTotalAllocatedBytes(true), GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalPauseDuration());
    var watch = Stopwatch.StartNew();
    var workers = Enumerable.Range(0, threads).Select(_ => new Thread(() =>
    {
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            template.Render(record);
            Interlocked.Increment(ref documents);
        }
    })).ToArray();
    foreach (var worker in workers)
    {
        worker.Start();
    }

    while (workers.Any(worker => worker.IsAlive))
    {
        peak = Math.Max(peak, GC.GetTotalMemory(false));
        Thread.Sleep(5);
    }

    var elapsed = watch.Elapsed;
    double Per100(int before, int generation) => (GC.CollectionCount(generation) - before) * 100d / documents;
    return new Result(
        documents / elapsed.TotalSeconds,
        (GC.GetTotalAllocatedBytes(true) - allocated) / 1048576d / documents,
        Per100(gen0, 0),
        Per100(gen1, 1),
        Per100(gen2, 2),
        (GC.GetTotalPauseDuration() - pause) / elapsed,
        peak / 1048576d);
}

internal sealed record Result(double PerSecond, double Megabytes, double Gen0, double Gen1, double Gen2, double Pause, double Peak);
