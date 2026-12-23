using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Every <c>md</c> code block in the user documentation is a template, or part of one, that parses: a snippet can't
/// keep syntax the library no longer reads. A snippet with only front matter gets a body line; fonts are left out,
/// because their files aren't next to the docs. A <c>yaml</c> block that starts with a <c># path.yml</c> comment is a
/// brand file the snippets of its document can name. A snippet also has no template warnings.
/// </summary>
public sealed partial class DocsSnippetTests
{
    private static readonly string[] Documents =
    [
        "docs/templating/template-format.md",
        "docs/templating/library-usage.md",
        "docs/templating/cli-examples.md",
        "docs/QUICKSTART.md",
        "docs/FOR_AGENTS.md",
        "docs/index.md",
        "README.md",
        "Net.Code.Pdf.Templating/README.md",
    ];

    public static IEnumerable<(string, int)> Snippets()
    {
        var data = new List<(string, int)>();
        foreach (var document in Documents)
        {
            var path = Path.Combine(RepositoryRoot(), document);
            if (!File.Exists(path))
            {
                continue;
            }

            for (var index = 0; index < Extract(File.ReadAllText(path)).Count; index++)
            {
                data.Add((document, index));
            }
        }

        return data;
    }

    [Test]
    [MethodDataSource(nameof(Snippets))]
    public async Task MarkdownSnippet_Parses(string document, int index)
    {
        var snippet = Extract(File.ReadAllText(Path.Combine(RepositoryRoot(), document)))[index];

        Exception? exception = null;
        try
        {
            DocumentTemplate.Parse(Complete(snippet), new TemplateOptions { Name = $"{document} #{index}", Assets = BrandFiles(document) });
        }
        catch (Exception e)
        {
            exception = e;
        }

        await Assert.That(exception is null).IsTrue().Because($"{document}, md snippet {index}:\n{snippet}\n{exception?.Message}");
    }

    // A snippet shows what to write, so it reads as it looks: no template warnings. Snippets that show a warning on
    // purpose are fenced as text.
    [Test]
    [MethodDataSource(nameof(Snippets))]
    public async Task MarkdownSnippet_HasNoWarnings(string document, int index)
    {
        var snippet = Extract(File.ReadAllText(Path.Combine(RepositoryRoot(), document)))[index];

        var template = DocumentTemplate.Parse(
            Complete(snippet),
            new TemplateOptions { Name = $"{document} #{index}", Assets = BrandFiles(document) });

        await Assert.That(template.Warnings.Count == 0).IsTrue().Because($"{document}, md snippet {index}:\n{snippet}\n{string.Join("\n", template.Warnings)}");
    }

    [Test]
    public async Task Documents_HaveSnippets()
    {
        await Assert.That(Extract(File.ReadAllText(Path.Combine(RepositoryRoot(), "docs/templating/template-format.md"))).Count > 10).IsTrue();
    }

    // The md fences, with their own length of backticks (a ````md fence holds ``` lines).
    private static List<string> Extract(string markdown)
    {
        var snippets = new List<string>();
        var text = markdown.Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (Match match in Fence().Matches(text))
        {
            snippets.Add(match.Groups["body"].Value);
        }

        return snippets;
    }

    // The brand files of a document: yaml blocks named by a first-line comment, their fonts left out as in templates.
    private static InMemoryAssetProvider BrandFiles(string document)
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot(), document)).Replace("\r\n", "\n", StringComparison.Ordinal);
        return new InMemoryAssetProvider(BrandFence().Matches(text).Select(match =>
        {
            var body = FontsBlock().Replace(match.Groups["body"].Value, string.Empty);
            body = FontName().Replace(body, string.Empty);
            return new KeyValuePair<string, byte[]>(match.Groups["name"].Value, System.Text.Encoding.UTF8.GetBytes(body));
        }));
    }

    // Front matter only: add a body. Declared fonts: drop them (and the theme font that names them).
    private static string Complete(string snippet)
    {
        var text = FontsBlock().Replace(snippet, string.Empty);
        if (FontsBlock().IsMatch(snippet))
        {
            text = FontName().Replace(text, string.Empty);
        }

        var body = text.StartsWith("---\n", StringComparison.Ordinal) && text.IndexOf("\n---", 3, StringComparison.Ordinal) is var end and > 0
            ? text[(end + 4)..]
            : text;
        return string.IsNullOrWhiteSpace(body) ? text + "\nBody\n" : text;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Net.Code.Pdf.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (Net.Code.Pdf.slnx) not found.");
    }

    [GeneratedRegex(@"^(?<fence>`{3,})md\n(?<body>.*?)^\k<fence>\n", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Fence();

    [GeneratedRegex(@"^```yaml\n# (?<name>[^\s]+\.yml)\n(?<body>.*?)^```\n", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex BrandFence();

    [GeneratedRegex(@"^fonts:\n(?:[ \t]+.*\n)*", RegexOptions.Multiline)]
    private static partial Regex FontsBlock();

    [GeneratedRegex(@"^[ \t]+(?:fontName|codeFontName|fallbackFonts):.*\n", RegexOptions.Multiline)]
    private static partial Regex FontName();
}
