using System.Text;
using System.Text.RegularExpressions;

namespace Net.Code.Pdf.Templating.Markdown;

/// <summary>A footnote definition, <c>[^label]: text</c>: its label, first body line and text (lines joined).</summary>
internal sealed record MdFootnoteDefinition(string Label, int Line, string Text);

/// <summary>
/// The footnote extension (as on GitHub): a line <c>[^label]: text</c> at the left margin, outside code blocks, defines
/// a note; the lines after it that are indented belong to it. <see cref="Extract"/> blanks those lines, so the rest
/// parses as CommonMark with the same line numbers, and returns the definitions (the first of a label wins).
/// </summary>
internal static partial class MdFootnotes
{
    public static (string Markdown, IReadOnlyList<MdFootnoteDefinition> Definitions) Extract(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        if (!markdown.Contains("[^", StringComparison.Ordinal))
        {
            return (markdown, []);
        }

        var lines = markdown.Split('\n');
        var definitions = new List<MdFootnoteDefinition>();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? fence = null;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var fenceMatch = Fence().Match(line);
            if (fence is null && fenceMatch.Success)
            {
                fence = fenceMatch.Groups[1].Value;
                continue;
            }

            if (fence is not null)
            {
                if (fenceMatch.Success && fenceMatch.Groups[1].Value.StartsWith(fence[0]) &&
                    fenceMatch.Groups[1].Value.Length >= fence.Length && line.Trim().Trim(fence[0]).Length == 0)
                {
                    fence = null;
                }

                continue;
            }

            var definition = Definition().Match(line);
            if (!definition.Success)
            {
                continue;
            }

            var text = new StringBuilder(definition.Groups[2].Value.Trim());
            var first = index;
            lines[index] = string.Empty;
            while (index + 1 < lines.Length && lines[index + 1].Length > 0 && lines[index + 1][0] is ' ' or '\t' &&
                   lines[index + 1].Trim().Length > 0)
            {
                index++;
                text.Append('\n').Append(lines[index].Trim());
                lines[index] = string.Empty;
            }

            if (labels.Add(definition.Groups[1].Value))
            {
                definitions.Add(new MdFootnoteDefinition(definition.Groups[1].Value, first + 1, text.ToString()));
            }
        }

        return definitions.Count == 0 ? (markdown, definitions) : (string.Join('\n', lines), definitions);
    }

    [GeneratedRegex(@"^\[\^([^\]\s]+)\]:[ \t]?(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Definition();

    [GeneratedRegex(@"^ {0,3}(`{3,}|~{3,})", RegexOptions.CultureInvariant)]
    private static partial Regex Fence();
}
