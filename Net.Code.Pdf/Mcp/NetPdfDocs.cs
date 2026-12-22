using System.Reflection;

namespace Net.Code.Pdf.Mcp;

/// <summary>A resource of the MCP server: a page of the documentation, as Markdown.</summary>
internal sealed record McpResourceDefinition(string Uri, string Name, string Title, string Description, Func<string> Read);

/// <summary>
/// The documentation the MCP server offers, read from the pages of <c>docs/</c> embedded in this assembly at build
/// time (one source of truth): the template format, its checks section, the layout report, and the
/// <c>author-template</c> prompt, which is the marked section of <c>docs/agents.md</c>.
/// </summary>
internal static class NetPdfDocs
{
    public const string PromptName = "author-template";

    private const string PromptStart = "<!-- prompt: author-template -->";
    private const string PromptEnd = "<!-- /prompt -->";

    public static IReadOnlyList<McpResourceDefinition> Resources { get; } =
    [
        new(
            "netpdf://docs/template-format",
            "template-format",
            "Template format",
            "The template format reference: front matter, data declaration, Markdown, directives, value formatting, fonts, checks and validation rules.",
            () => Read("template-format.md")),
        new(
            "netpdf://docs/checks",
            "checks",
            "Checks",
            "The checks a template declares in its front matter ('checks:'), from the template format reference.",
            () => Section(Read("template-format.md"), "## Checks")),
        new(
            "netpdf://docs/layout-report",
            "layout-report",
            "Layout report",
            "The layout report format: pages, blocks with their positions, and layout events.",
            () => Read("layout-report.md")),
        new(
            "netpdf://docs/author-template",
            "author-template",
            "Author a template",
            "The text of the prompt 'author-template', for clients that don't give an agent the server's prompts: how to write, check and review a template with the tools.",
            AuthorTemplatePrompt),
    ];

    public const string PromptDescription =
        "How to author a netpdf template with the tools: declare the data and the checks, write the body, validate and fix, check with cases, then snapshot for a person to approve.";

    /// <summary>The text of the <c>author-template</c> prompt: the marked section of <c>docs/agents.md</c>.</summary>
    public static string AuthorTemplatePrompt()
    {
        var page = Read("agents.md");
        var start = page.IndexOf(PromptStart, StringComparison.Ordinal);
        var end = page.IndexOf(PromptEnd, StringComparison.Ordinal);
        if (start < 0 || end < start)
        {
            throw new InvalidOperationException($"docs/agents.md has no '{PromptStart}' ... '{PromptEnd}' section.");
        }

        return page[(start + PromptStart.Length)..end].Trim().ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>
    /// The section of <paramref name="markdown"/> that starts with the heading line <paramref name="heading"/>, up to
    /// the next heading of the same or a higher level outside a code fence.
    /// </summary>
    public static string Section(string markdown, string heading)
    {
        var lines = markdown.ReplaceLineEndings("\n").Split('\n');
        var level = heading.TakeWhile(c => c == '#').Count();
        var start = Array.FindIndex(lines, line => line.TrimEnd() == heading);
        if (start < 0)
        {
            throw new InvalidOperationException($"The documentation has no '{heading}' heading.");
        }

        var end = lines.Length;
        string? fence = null;
        for (var i = start + 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimStart();
            if (fence is null && (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal)))
            {
                fence = line[..3];
                continue;
            }

            if (fence is not null)
            {
                if (line.StartsWith(fence, StringComparison.Ordinal))
                {
                    fence = null;
                }

                continue;
            }

            var hashes = line.TakeWhile(c => c == '#').Count();
            if (hashes >= 1 && hashes <= level && line.Length > hashes && line[hashes] == ' ')
            {
                end = i;
                break;
            }
        }

        return string.Join('\n', lines[start..end]).TrimEnd() + "\n";
    }

    private static string Read(string fileName)
    {
        var name = $"Net.Code.Pdf.Docs.{fileName}";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The documentation page '{name}' isn't embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
