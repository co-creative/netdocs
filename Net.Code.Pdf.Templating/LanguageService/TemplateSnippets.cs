using System.Text.RegularExpressions;

namespace Net.Code.Pdf.Templating.LanguageService;

/// <summary>
/// The snippets the playground's Insert menu and the completion list offer: one catalogue for both. Stops are
/// <c>${1:placeholder}</c> (selected in turn by Tab, in number order); a placeholder never contains braces.
/// </summary>
internal static partial class TemplateSnippets
{
    public static IReadOnlyList<TemplateSnippet> All { get; } =
    [
        new("table-data", "Table from data", "A table with one row per item of an array field", SnippetPlacement.Body,
            ":::table rowsFrom=${1:items}\n" +
            "| ${2:Description} | ${3:Amount} |\n" +
            "|---|---:|\n" +
            "| {{ ${4:description} }} | {{ ${5:amount} | currency:${6:EUR} }} |\n" +
            ":::\n"),
        new("table-static", "Static table", "A pipe table with a header row and one row", SnippetPlacement.Body,
            "| ${1:Name} | ${2:Value} |\n" +
            "|---|---|\n" +
            "| ${3:First} | ${4:1} |\n"),
        new("if", "If block", "Blocks shown only when a field is true", SnippetPlacement.Body,
            ":::if condition=\"${1:field}\"\n" +
            "${2:Shown when the field is true.}\n" +
            ":::\n"),
        new("each", "Each block", "Blocks repeated for every item of an array", SnippetPlacement.Body,
            ":::each from=${1:items}\n" +
            "- {{ ${2:name} }}\n" +
            ":::\n"),
        new("group", "Group", "Blocks kept together on one page", SnippetPlacement.Body,
            ":::group\n" +
            "${1:These blocks stay on one page.}\n" +
            ":::\n"),
        new("columns", "Columns", "Blocks next to each other: an image beside text", SnippetPlacement.Body,
            ":::columns alignment=${1:middle}\n" +
            ":::column width=${2:5}\n" +
            "${3:The first column.}\n" +
            ":::\n" +
            ":::column\n" +
            "${4:The second column.}\n" +
            ":::\n" +
            ":::\n"),
        new("image", "Image", "An image with a width in cm", SnippetPlacement.Body,
            ":::image path=\"${1:logo.png}\" width=${2:3}\n" +
            ":::\n"),
        new("paragraph", "Positioned paragraph", "A paragraph at a fixed position on the page (cm)", SnippetPlacement.Body,
            ":::paragraph left=${1:2} top=${2:3} width=${3:8}\n" +
            "${4:Text at a fixed position.}\n" +
            ":::\n"),
        new("spacer", "Spacer", "Vertical space (cm)", SnippetPlacement.Body,
            ":::spacer height=${1:0.5}\n" +
            ":::\n"),
        new("page-break", "Page break", "Start a new page", SnippetPlacement.Body,
            ":::pageBreak\n" +
            ":::\n"),
        new("toc", "Table of contents", "The headings after it with their page numbers", SnippetPlacement.Body,
            ":::toc levels=${1:2}\n" +
            ":::\n"),
        new("footnote", "Footnote", "A reference and its note, numbered and printed with the notes", SnippetPlacement.Body,
            "[^${1:1}]\n\n" +
            "[^${1:1}]: ${2:The note.}\n"),
        new("footnotes", "Notes here", "Print the notes referenced so far (the rest print at the end)", SnippetPlacement.Body,
            ":::footnotes\n" +
            ":::\n"),
        new("list", "List", "A bullet list", SnippetPlacement.Body,
            "- ${1:First item}\n" +
            "- ${2:Second item}\n"),
        new("code", "Code block", "A fenced code block in the code font", SnippetPlacement.Body,
            "```\n" +
            "${1:code}\n" +
            "```\n"),
        new("link", "Link", "A link to a web address", SnippetPlacement.Body,
            "[${1:text}](${2:https://example.com})"),
        new("data", "Data declaration", "The data: section of the front matter: the fields of a record", SnippetPlacement.FrontMatter,
            "data:\n" +
            "  ${1:name}: ${2:string}\n"),
        new("checks", "Checks", "The checks: section of the front matter: what must be true of every document", SnippetPlacement.FrontMatter,
            "checks:\n" +
            "  - name: ${1:fits one page}\n" +
            "    pages: { max: ${2:1} }\n" +
            "  - onPage: { field: ${3:total}, page: ${4:last} }\n" +
            "  - shown: [${5:customer.name}]\n" +
            "  - noEvents: ${6:all}\n" +
            "  - allFieldsShown: true\n"),
    ];

    /// <summary>The text with every stop replaced by its placeholder, as inserting and pressing Tab through it gives.</summary>
    public static string Fill(string text) => Stop().Replace(text, match => match.Groups["placeholder"].Value);

    [GeneratedRegex(@"\$\{(?:\d+:)?(?<placeholder>[^{}]*)\}")]
    private static partial Regex Stop();
}
