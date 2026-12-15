using System.Text;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Markdown;

/// <summary>
/// The placeholder layer, read before Markdown: every placeholder (<c>{{ path | filter }}</c>) and every escape of
/// the placeholder syntax (<c>\{{</c>, <c>\}}</c>, <c>\\</c> before braces) becomes one character of the Unicode
/// private use area, which Markdown parses as an ordinary character (neither whitespace nor punctuation). After
/// parsing, <see cref="Restore(MdNode)"/> puts the source text back in the tree's text, code and destinations, where the
/// template compiler binds it as before. So Markdown never sees the inside of a placeholder (a filter's <c>|</c>
/// can't split a table cell), and a value bound later is never Markdown.
/// </summary>
internal sealed class MdPlaceholders
{
    public const char First = '';
    public const char Last = '';

    private readonly List<string> _sources = [];

    /// <summary>The template body with placeholders and escapes replaced by private-use characters.</summary>
    public string Protect(string body)
    {
        var result = new StringBuilder(body.Length);
        var position = 0;
        foreach (var match in MarkdownTemplateDocumentCompiler.PlaceholderPattern().EnumerateMatches(body))
        {
            result.Append(body, position, match.Index - position);
            if (_sources.Count > Last - First)
            {
                throw new InvalidOperationException($"A template may have at most {Last - First + 1} placeholders and escaped braces.");
            }

            result.Append((char)(First + _sources.Count));
            var source = body.Substring(match.Index, match.Length);
            _sources.Add(source);

            // A placeholder written over several lines keeps its line breaks after it, so later lines keep their numbers.
            result.Append('\n', source.AsSpan().Count('\n'));
            position = match.Index + match.Length;
        }

        result.Append(body, position, body.Length - position);
        return result.ToString();
    }

    /// <summary>Whether the template itself uses the private use area, which the layer reserves.</summary>
    public static int IndexOfReserved(string body) => body.AsSpan().IndexOfAnyInRange(First, Last);

    /// <summary>Puts the source text of placeholders and escapes back in every text of the tree.</summary>
    public void Restore(MdNode document)
    {
        foreach (var node in document.Descendants())
        {
            node.Literal = Restore(node.Literal);
            node.Destination = Restore(node.Destination);
            node.Title = Restore(node.Title);
            node.Info = Restore(node.Info);
        }
    }

    /// <summary>
    /// Splits text of the parsed tree into literal text and placeholders: an escape (<c>\{{</c>, <c>\}}</c>, <c>\\</c>)
    /// gives its literal character(s), a placeholder its source (<c>{{ path | filter }}</c>). Braces that Markdown
    /// produced (<c>\{\{</c>, <c>&amp;#123;</c>) stay literal, because only the layer's characters are placeholders.
    /// </summary>
    public IEnumerable<(bool IsPlaceholder, string Text)> Split(string text)
    {
        var literal = new StringBuilder();
        foreach (var c in text)
        {
            var index = c - First;
            if (c is < First or > Last || index >= _sources.Count)
            {
                literal.Append(c);
                continue;
            }

            // An escaped backslash is matched with the braces after it (a lookahead), so its source alone is "\\".
            var source = _sources[index];
            var match = MarkdownTemplateDocumentCompiler.PlaceholderPattern().Match(source);
            if (source == "\\\\")
            {
                literal.Append('\\');
            }
            else if (match.Groups["escape"].Success)
            {
                literal.Append(source.AsSpan(1));
            }
            else
            {
                if (literal.Length > 0)
                {
                    yield return (false, literal.ToString());
                    literal.Clear();
                }

                yield return (true, source);
            }
        }

        if (literal.Length > 0)
        {
            yield return (false, literal.ToString());
        }
    }

    public string? Restore(string? text)
    {
        if (text is null || text.AsSpan().IndexOfAnyInRange(First, Last) < 0)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var index = c - First;
            if (c is >= First and <= Last && index < _sources.Count)
            {
                result.Append(_sources[index]);
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }
}
