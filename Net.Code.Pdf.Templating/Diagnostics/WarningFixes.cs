using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating.Diagnostics;

/// <summary>
/// The lines of a template body as written (before the placeholder layer), with the template line of body line 1.
/// </summary>
internal sealed class BodySource(IReadOnlyList<string> lines, int firstLine)
{
    public int Count => lines.Count;

    /// <summary>The text of 1-based body <paramref name="line"/>; empty outside the body.</summary>
    public string Text(int line) => line < 1 || line > lines.Count ? string.Empty : lines[line - 1];

    /// <summary>The template line of body <paramref name="line"/>.</summary>
    public int TemplateLine(int line) => firstLine + line - 1;

    /// <summary>The range of body lines <paramref name="first"/> to <paramref name="last"/>, whole, in template coordinates.</summary>
    public SourceRange Lines(int first, int last) => new(TemplateLine(first), 1, TemplateLine(last), Text(last).Length + 1);

    /// <summary>The range of a body line's text after <paramref name="column"/> (0-based), up to its end.</summary>
    public SourceRange Rest(int line, int column)
    {
        var text = Text(line);
        var end = text.TrimEnd().Length;
        return new SourceRange(TemplateLine(line), column + 1, TemplateLine(line), Math.Max(end, column) + 1);
    }
}

/// <summary>A warning's range and fixes, in template coordinates. Every warning fix is unsafe.</summary>
internal sealed record WarningLocation(SourceRange Range, IReadOnlyList<TemplateFix> Fixes)
{
    public TemplateWarning Apply(TemplateWarning warning) => warning with
    {
        Line = Range.Line,
        Column = Range.Column,
        EndLine = Range.EndLine,
        EndColumn = Range.EndColumn,
        Fixes = Fixes,
    };
}

/// <summary>
/// The ranges and fixes of the body warnings, read from the body as written. Container markers (<c>&gt;</c> of a
/// quote, the indentation of a list item) are kept as they are; only the text the warning is about changes.
/// </summary>
internal static partial class WarningFixes
{
    /// <summary>
    /// A setext heading: the underline is the range; the fixes write it as an ATX heading (<c>## text</c>), or put a
    /// blank line before the underline (a divider after <c>---</c>, text after <c>===</c>).
    /// </summary>
    public static WarningLocation SetextHeading(BodySource body, int startLine, int underlineLine, int level)
    {
        var underline = body.Text(underlineLine);
        var quote = QuotePrefix().Match(underline).Length;
        var markStart = quote + LeadingWhitespace(underline, quote);
        var range = body.Rest(underlineLine, markStart);

        var first = body.Text(startLine);
        var contentStart = FirstLinePrefix().Match(first).Length;
        var parts = new List<string> { first[contentStart..].Trim() };
        for (var line = startLine + 1; line < underlineLine; line++)
        {
            var text = body.Text(line);
            parts.Add(text[QuotePrefix().Match(text).Length..].Trim());
        }

        var heading = $"{new string('#', level)} {string.Join(' ', parts.Where(part => part.Length != 0))}";
        var mark = level == 1 ? "===" : "---";
        var asHeading = new TemplateFix(
            $"Write it as a level-{level} heading ('{new string('#', level)} ...')",
            [new SourceRange(body.TemplateLine(startLine), contentStart + 1, body.TemplateLine(underlineLine), underline.Length + 1).Replace(heading)],
            Safe: false);
        var blank = underline[..quote].TrimEnd();
        var asText = new TemplateFix(
            level == 1
                ? $"Put a blank line before '{mark}' (the text stays a paragraph)"
                : $"Put a blank line before '{mark}' (a divider after the paragraph)",
            [new SourceRange(body.TemplateLine(underlineLine), 1, body.TemplateLine(underlineLine), 1).Replace(blank + "\n")],
            Safe: false);
        return new WarningLocation(range, [asHeading, asText]);
    }

    /// <summary>
    /// An indented code block: its lines are the range; the fixes remove the indentation (a paragraph), or fence the
    /// lines with <c>```</c> (a code block that prints the same).
    /// </summary>
    public static WarningLocation IndentedCode(BodySource body, int startLine, int endLine)
    {
        while (endLine > startLine && IsBlank(body.Text(endLine)))
        {
            endLine--;
        }

        var lines = new List<string>();
        string? fencePrefix = null;
        for (var line = startLine; line <= endLine; line++)
        {
            var text = body.Text(line);
            if (IsBlank(text))
            {
                lines.Add(text);
                continue;
            }

            var unindented = Unindent(text);
            fencePrefix ??= unindented[..PrefixLength(unindented)];
            lines.Add(unindented);
        }

        fencePrefix ??= string.Empty;
        var first = body.Text(startLine);
        var whole = body.Lines(startLine, endLine);
        var range = whole with { Column = PrefixLength(first) + 1 };
        var paragraph = string.Join('\n', lines);
        var fenced = $"{fencePrefix}```\n{paragraph}\n{fencePrefix}```";
        return new WarningLocation(
            range,
            [
                new TemplateFix("Remove the indentation (a paragraph)", [whole.Replace(paragraph)], Safe: false),
                new TemplateFix("Fence it with ``` lines (a code block)", [whole.Replace(fenced)], Safe: false),
            ]);
    }

    /// <summary>A one-item ordered list that doesn't start at 1: the marker is the range; the fix escapes it (<c>5\.</c>).</summary>
    public static WarningLocation? OrderedListStart(BodySource body, int line, int start, char delimiter)
    {
        var text = body.Text(line);
        var match = OrderedMarker().Match(text);
        if (!match.Success ||
            !int.TryParse(match.Groups["number"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number != start || match.Groups["delimiter"].Value[0] != delimiter)
        {
            return null;
        }

        var number0 = match.Groups["number"].Index;
        var delimiterAt = match.Groups["delimiter"].Index;
        var range = SourceRange.OnLine(body.TemplateLine(line), number0 + 1, delimiterAt - number0 + 1);
        var escape = SourceRange.OnLine(body.TemplateLine(line), delimiterAt + 1, 0).Replace("\\");
        return new WarningLocation(range, [new TemplateFix($"Escape the number ('{start}\\{delimiter}')", [escape], Safe: false)]);
    }

    /// <summary>
    /// Brackets that print as text: the bracketed text is the range; the fix escapes its <c>[</c>. Searched from the
    /// block's first line to its end (a blank line).
    /// </summary>
    public static WarningLocation? UndefinedReference(BodySource body, int blockLine, string text)
    {
        var firstPart = text.Split('\n')[0];
        for (var line = blockLine; line <= body.Count; line++)
        {
            var source = body.Text(line);
            if (line > blockLine && IsBlank(source))
            {
                return null;
            }

            var index = source.IndexOf(firstPart, StringComparison.Ordinal);
            if (index >= 0 && (index == 0 || source[index - 1] != '\\'))
            {
                var range = SourceRange.OnLine(body.TemplateLine(line), index + 1, firstPart.Length);
                var escaped = firstPart.Replace("[", "\\[", StringComparison.Ordinal);
                return new WarningLocation(range, [new TemplateFix($"Escape the brackets ('{escaped}')", [range.Replace(escaped)], Safe: false)]);
            }
        }

        return null;
    }

    /// <summary>
    /// A run of <paramref name="count"/> blank lines from body line <paramref name="first"/> that counts as one: the
    /// extra lines are the range; the fix removes them.
    /// </summary>
    public static WarningLocation CollapsedBlankLines(BodySource body, int first, int count)
    {
        var range = body.Lines(first + 1, first + count - 1);
        var remove = new SourceRange(body.TemplateLine(first + 1), 1, body.TemplateLine(first + count), 1).Replace(string.Empty);
        return new WarningLocation(range, [new TemplateFix("Remove the extra blank lines", [remove], Safe: false)]);
    }

    // Removes four columns of indentation before the text (after any quote markers): a tab, else up to four spaces.
    private static string Unindent(string text)
    {
        var quote = QuotePrefix().Match(text).Length;
        var end = quote + LeadingWhitespace(text, quote);
        var remove = 0;
        if (end > quote && text[end - 1] == '\t')
        {
            remove = 1;
        }
        else
        {
            while (remove < 4 && end - remove > quote && text[end - remove - 1] == ' ')
            {
                remove++;
            }
        }

        return new StringBuilder(text).Remove(end - remove, remove).ToString();
    }

    private static int PrefixLength(string text)
    {
        var quote = QuotePrefix().Match(text).Length;
        return quote + LeadingWhitespace(text, quote);
    }

    private static int LeadingWhitespace(string text, int from)
    {
        var count = 0;
        while (from + count < text.Length && text[from + count] is ' ' or '\t')
        {
            count++;
        }

        return count;
    }

    private static bool IsBlank(string line) => line.All(c => c is ' ' or '\t' or '>');

    // Quote markers: '>' with up to three spaces before and one optional space after, repeated.
    [GeneratedRegex(@"^(?:[ \t]{0,3}>[ \t]?)*")]
    private static partial Regex QuotePrefix();

    // What comes before a block's text on its first line: quote markers, list markers and indentation.
    [GeneratedRegex(@"^(?:[ \t]*>[ \t]?|[ \t]*(?:[-+*]|\d{1,9}[.)])(?:[ \t]+|$))*[ \t]*")]
    private static partial Regex FirstLinePrefix();

    [GeneratedRegex(@"^(?:[ \t]*>[ \t]?|[ \t]*[-+*][ \t]+)*[ \t]*(?<number>\d{1,9})(?<delimiter>[.)])")]
    private static partial Regex OrderedMarker();
}
