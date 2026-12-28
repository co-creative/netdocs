using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating;

// Renders many documents and writes one line for each: its name and the hashes of its PDF, layout report and SVG pages,
// or its error. compare.sh runs it with two versions of the library and compares the lines.
// Arguments: the repository root, the stress template, the output file and, when both versions know its syntax, the second
// stress template.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Directory.SetCurrentDirectory(args[0]);
var stress = File.ReadAllText(args[1]).ReplaceLineEndings("\n");
var results = new ConcurrentDictionary<string, string>();
var jobs = new List<Action>();

foreach (var template in Directory.GetFiles("example", "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
{
    var folder = Path.GetDirectoryName(template)!;
    var data = Path.Combine(folder, "..", "data");
    if (Path.GetFileName(folder) == "templates" && Directory.Exists(data))
    {
        foreach (var file in Directory.GetFiles(data, "*.json").Order(StringComparer.Ordinal))
        {
            AddExample(template, folder, file);
        }
    }
}

// The features the examples combine little, at every page height, so each of them meets the end of a page.
using var none = JsonDocument.Parse("{}");
var noData = none.RootElement;
for (var step = 60; step <= 300; step++)
{
    var height = Number(step / 10d);
    foreach (var notes in new[] { "page", "end" })
    {
        foreach (var keep in new[] { "true", "false" })
        {
            var text = stress.Replace("HEIGHT", height).Replace("NOTES", notes).Replace("KEEP", keep);
            jobs.Add(() => Render($"stress|notes={notes}|keep={keep}|height={height}", text, "example/booklet/templates", noData, tagged: true));
        }
    }
}

if (args.Length > 3)
{
    var recent = File.ReadAllText(args[3]).ReplaceLineEndings("\n");
    for (var step = 60; step <= 300; step += 2)
    {
        var height = Number(step / 10d);
        jobs.Add(() => Render($"stress-new|height={height}", recent.Replace("HEIGHT", height), "example/booklet/templates", noData, tagged: true));
    }
}

// Two of these run at the same time.
Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, job => job());
File.WriteAllLines(args[2], results.OrderBy(result => result.Key, StringComparer.Ordinal).Select(result => $"{result.Key} => {result.Value}"));
return;

// Every record, plain and tagged; the first one on pages of many heights; and the edge cases made from it.
void AddExample(string template, string folder, string file)
{
    var text = File.ReadAllText(template).ReplaceLineEndings("\n");
    var records = JsonDocument.Parse(File.ReadAllText(file)).RootElement.EnumerateArray().ToArray();
    var name = $"{Path.GetFileName(template)}|{Path.GetFileName(file)}";
    if (!Fits(text, folder, records[0]))
    {
        return;
    }

    for (var index = 0; index < records.Length; index++)
    {
        var (record, number) = (records[index], index);
        jobs.Add(() => Render($"{name}|{number}", text, folder, record, tagged: false));
        jobs.Add(() => Render($"{name}|{number}|tagged", text, folder, record, tagged: true));
    }

    for (var step = 16; step <= 60; step++)
    {
        var height = Number(step / 2d);
        jobs.Add(() => Render($"{name}|height={height}", WithPageHeight(text, height), folder, records[0], tagged: true));
    }

    jobs.Add(() =>
    {
        try
        {
            var cases = Parse(text, folder).GenerateEdgeCases(records[0], new EdgeCaseOptions { ManyItems = 60 });
            foreach (var record in JsonDocument.Parse(cases).RootElement.EnumerateArray())
            {
                Render($"{name}|case {record.GetProperty("$case")}", text, folder, record, tagged: false);
            }
        }
        catch (DocumentTemplateException ex)
        {
            results[$"{name}|cases"] = $"error {ex.Message}";
        }
    });
}

// Whether the data is meant for this template: an example can have several of both in its folders.
static bool Fits(string text, string folder, JsonElement record)
{
    try
    {
        return Parse(text, folder).Validate([record]).IsValid;
    }
    catch (DocumentTemplateException)
    {
        return false;
    }
}

// An error is a result too: its message must stay the same.
void Render(string name, string text, string folder, JsonElement record, bool tagged)
{
    try
    {
        var template = Parse(text, folder);
        var settings = new RenderSettings { Tagged = tagged };
        var pdf = template.Render(record, settings);
        var report = template.LayoutAsync(record, settings).GetAwaiter().GetResult();
        var pages = template.RenderSvgPagesAsync(record, settings).GetAwaiter().GetResult();
        results[name] = $"pdf {Hash(pdf)} report {Hash(Encoding.UTF8.GetBytes(report.ToJson()))} svg {Hash(Encoding.UTF8.GetBytes(string.Concat(pages)))} pages {report.Pages.Count}";
    }
    catch (Exception ex)
    {
        results[name] = $"error {ex.GetType().Name} {ex.Message.ReplaceLineEndings(" ")}";
    }
}

static DocumentTemplate Parse(string text, string folder) =>
    DocumentTemplate.Parse(text, new TemplateOptions { Assets = new DirectoryAssetProvider(".", folder) });

static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..16];

static string Number(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

// The template on pages of A5 width and the given height (cm), whatever its front matter says of the size.
static string WithPageHeight(string text, string height)
{
    var size = $"  width: 14.8\n  height: {height}";
    var named = new Regex(@"^  size: \w+", RegexOptions.Multiline);
    var page = new Regex("^page:[^\n]*\n", RegexOptions.Multiline);
    return named.IsMatch(text) ? named.Replace(text, size, 1)
        : page.IsMatch(text) ? page.Replace(text, match => $"{match.Value}{size}\n", 1)
        : new Regex("^---\n").Replace(text, $"---\npage:\n{size}\n", 1);
}
