using System.Text;
using Net.Code.Pdf.Templating.Markdown;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// The "CommonMark body" and "Pipe tables" requirements of specs/markdown-templates/spec.md: every example of
/// CommonMark 0.31.2, and the table examples of the GitHub spec, parse to their expected HTML.
/// </summary>
public sealed class CommonMarkConformanceTests
{
    public static IEnumerable<(int, string)> CommonMarkExamples() => Data("CommonMark.spec.txt");

    public static IEnumerable<(int, string)> TableExamples() => Data("CommonMark.gfm-tables.txt");

    [Test]
    [MethodDataSource(nameof(CommonMarkExamples))]
    public async Task CommonMark_Example_GivesTheSpecifiedHtml(int number, string section)
    {
        var example = SpecExample.Load("CommonMark.spec.txt").Single(candidate => candidate.Number == number);

        await Assert.That(Render(example.Markdown)).IsEqualTo(example.Html);
        await Assert.That(section).IsNotEmpty();
    }

    [Test]
    [MethodDataSource(nameof(TableExamples))]
    public async Task GitHubTable_Example_GivesTheSpecifiedHtml(int number, string section)
    {
        var example = SpecExample.Load("CommonMark.gfm-tables.txt").Single(candidate => candidate.Number == number);

        await Assert.That(Render(example.Markdown)).IsEqualTo(example.Html);
        await Assert.That(section).IsNotEmpty();
    }

    [Test]
    public async Task Spec_HasAllExamples()
    {
        await Assert.That(SpecExample.Load("CommonMark.spec.txt").Count).IsEqualTo(652);
        await Assert.That(SpecExample.Load("CommonMark.gfm-tables.txt").Count).IsEqualTo(8);
    }

    // The placeholder layer is part of every parse; no example contains double braces, so it changes nothing.
    private static string Render(string markdown)
    {
        var placeholders = new MdPlaceholders();
        var document = MdBlockParser.Parse(placeholders.Protect(markdown));
        placeholders.Restore(document);
        return CommonMarkHtml.Render(document);
    }

    private static IEnumerable<(int, string)> Data(string resource)
    {
        var data = new List<(int, string)>();
        foreach (var example in SpecExample.Load(resource))
        {
            data.Add((example.Number, example.Section));
        }

        return data;
    }

    private sealed record SpecExample(int Number, string Section, string Markdown, string Html)
    {
        private const string Fence = "````````````````````````````````";
        private static readonly Dictionary<string, List<SpecExample>> Cache = [];
        private static readonly Lock CacheLock = new();

        // Reads the examples the way the specification's own test runner does: between fence lines, the Markdown and
        // the HTML separated by a line with a single '.', and '→' standing for a tab.
        public static List<SpecExample> Load(string resource)
        {
            lock (CacheLock)
            {
                if (Cache.TryGetValue(resource, out var cached))
                {
                    return cached;
                }

                using var stream = typeof(SpecExample).Assembly.GetManifestResourceStream(resource)
                    ?? throw new InvalidOperationException($"Missing resource {resource}.");
                using var reader = new StreamReader(stream, Encoding.UTF8);
                var lines = reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n');
                var examples = new List<SpecExample>();
                var section = string.Empty;
                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith('#'))
                    {
                        section = lines[i].TrimStart('#').Trim();
                    }

                    if (!lines[i].StartsWith(Fence + " example", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var markdown = new StringBuilder();
                    var html = new StringBuilder();
                    var target = markdown;
                    for (i++; i < lines.Length && lines[i] != Fence; i++)
                    {
                        if (lines[i] == "." && target == markdown)
                        {
                            target = html;
                            continue;
                        }

                        target.Append(lines[i].Replace('→', '\t')).Append('\n');
                    }

                    examples.Add(new SpecExample(examples.Count + 1, section.Length == 0 ? "Tables" : section, markdown.ToString(), html.ToString()));
                }

                Cache[resource] = examples;
                return examples;
            }
        }
    }
}
