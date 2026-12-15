using System.Text;
using Net.Code.Pdf.Templating.Markdown;

namespace Net.Code.Pdf.UnitTests.CommonMark;

/// <summary>
/// The "CommonMark body" and "Pipe tables" requirements of specs/markdown-templates/spec.md: every example of
/// CommonMark 0.31.2, and the table examples of the GitHub spec, parse to their expected HTML.
/// </summary>
public sealed class CommonMarkConformanceTests
{
    public static TheoryData<int, string> CommonMarkExamples() => Data("CommonMark.spec.txt");

    public static TheoryData<int, string> TableExamples() => Data("CommonMark.gfm-tables.txt");

    [Theory]
    [MemberData(nameof(CommonMarkExamples))]
    public void CommonMark_Example_GivesTheSpecifiedHtml(int number, string section)
    {
        var example = SpecExample.Load("CommonMark.spec.txt").Single(candidate => candidate.Number == number);

        Assert.Equal(example.Html, Render(example.Markdown));
        Assert.NotEmpty(section);
    }

    [Theory]
    [MemberData(nameof(TableExamples))]
    public void GitHubTable_Example_GivesTheSpecifiedHtml(int number, string section)
    {
        var example = SpecExample.Load("CommonMark.gfm-tables.txt").Single(candidate => candidate.Number == number);

        Assert.Equal(example.Html, Render(example.Markdown));
        Assert.NotEmpty(section);
    }

    [Fact]
    public void Spec_HasAllExamples()
    {
        Assert.Equal(652, SpecExample.Load("CommonMark.spec.txt").Count);
        Assert.Equal(8, SpecExample.Load("CommonMark.gfm-tables.txt").Count);
    }

    // The placeholder layer is part of every parse; no example contains double braces, so it changes nothing.
    private static string Render(string markdown)
    {
        var placeholders = new MdPlaceholders();
        var document = MdBlockParser.Parse(placeholders.Protect(markdown));
        placeholders.Restore(document);
        return CommonMarkHtml.Render(document);
    }

    private static TheoryData<int, string> Data(string resource)
    {
        var data = new TheoryData<int, string>();
        foreach (var example in SpecExample.Load(resource))
        {
            data.Add(example.Number, example.Section);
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
