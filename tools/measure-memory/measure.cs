// Measures what a render allocates and what it keeps alive, for tables, prose and mixed text of growing size:
//
//   dotnet run -c Release tools/measure-memory/measure.cs
//
// "Allocated" is everything allocated by the call. "Live" is the managed heap that survives a full collection while the
// result is still held: the layout report's call holds the report, so its number is an upper bound for a layout. "Peak" is
// the largest heap seen by a sampler during the render; it depends on when the collector runs, so compare it only roughly.
#:project ../../Net.Code.Pdf.Templating/Net.Code.Pdf.Templating.csproj
#:property PublishAot=false
#:property TreatWarningsAsErrors=false
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const string sentence = "The quick brown fox jumps over the lazy dog while the invoice waits for its **approval** and payment. ";

var table = DocumentTemplate.Parse("""
    ---
    documentTitle: Rows
    ---
    :::table rowsFrom="rows"
    | Date | Description | Quantity | Amount |
    |---|---|---:|---:|
    | {{ date }} | {{ text }} | {{ quantity }} | {{ amount \| number:2 }} |
    :::
    """.Replace("\\|", "|"));

object Rows(int count) => new
{
    rows = Enumerable.Range(1, count).Select(i => new { date = "2026-12-28", text = $"Consulting and support, item {i}", quantity = i % 9 + 1, amount = i * 1.25m }).ToArray()
};

var prose = (string frontMatter, int count) => DocumentTemplate.Parse(frontMatter + string.Join("\n\n", Enumerable.Range(1, count).Select(i => $"{i}: " + string.Concat(Enumerable.Repeat(sentence, 6)))));

Run("warm-up", table, Rows(50), 50, print: false);
Console.WriteLine($"{"document",-18}{"ms",8}{"PDF KB",9}{"alloc MB",10}{"layout MB",11}{"KB/unit",9}{"peak MB",9}");
foreach (var count in new[] { 1_000, 10_000 })
{
    Run($"table {count} rows", table, Rows(count), count, print: true);
}

foreach (var even in new[] { "", "---\ntheme:\n  evenSpacing: true\nstyles:\n  paragraph: { alignment: justify }\n---\n" })
{
    Run(even.Length == 0 ? "prose 2000 par." : "same, even", prose(even, 2_000), new { }, 2_000, print: true);
}

static void Run(string name, DocumentTemplate template, object record, int units, bool print)
{
    // Binding the record is part of a render, serialising an object to JSON first is too: so pass JSON.
    var json = System.Text.Json.JsonSerializer.SerializeToElement(record);
    var layout = Allocated(() => template.LayoutAsync(json).GetAwaiter().GetResult());
    byte[] pdf = [];
    var baseline = Collected();
    long peak = 0;
    using var stop = new CancellationTokenSource();
    var sampler = new Thread(() =>
    {
        while (!stop.IsCancellationRequested)
        {
            peak = Math.Max(peak, GC.GetTotalMemory(false));
            Thread.Sleep(1);
        }
    });
    sampler.Start();
    var watch = Stopwatch.StartNew();
    var all = Allocated(() => pdf = template.Render(json));
    watch.Stop();
    stop.Cancel();
    sampler.Join();
    if (print)
    {
        Console.WriteLine($"{name,-18}{watch.ElapsedMilliseconds,8}{pdf.Length / 1024,9}{all / 1048576.0,10:0.0}{layout / 1048576.0,11:0.0}{all / 1024.0 / units,9:0.0}{(peak - baseline) / 1048576.0,9:0.0}");
    }
}

static long Allocated(Func<object> action)
{
    var before = GC.GetAllocatedBytesForCurrentThread();
    GC.KeepAlive(action());
    return GC.GetAllocatedBytesForCurrentThread() - before;
}

static long Collected()
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    return GC.GetTotalMemory(true);
}
