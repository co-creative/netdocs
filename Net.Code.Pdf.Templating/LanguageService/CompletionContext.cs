namespace Net.Code.Pdf.Templating.LanguageService;

/// <summary>What the text at the cursor asks for.</summary>
internal enum CompletionContextKind
{
    /// <summary>Nothing to complete (prose, a comment, a closing line, ...).</summary>
    None,

    /// <summary>A front matter key at <see cref="CompletionContext.Section"/>.</summary>
    FrontMatterKey,

    /// <summary>The value of the front matter key <see cref="CompletionContext.Name"/> at <see cref="CompletionContext.Section"/>.</summary>
    FrontMatterValue,

    /// <summary>A directive name after <c>:::</c>.</summary>
    DirectiveName,

    /// <summary>An attribute of the directive <see cref="CompletionContext.Name"/>.</summary>
    DirectiveAttribute,

    /// <summary>The value of attribute <see cref="CompletionContext.Attribute"/> of directive <see cref="CompletionContext.Name"/>.</summary>
    DirectiveAttributeValue,

    /// <summary>A field path: inside <c>{{ }}</c>, a <c>rowsFrom</c> value or a <c>:::if</c> condition.</summary>
    Path,

    /// <summary>A filter name after <c>|</c> in a placeholder.</summary>
    Filter,

    /// <summary>The argument of filter <see cref="CompletionContext.Name"/>, after <c>filter:</c>.</summary>
    FilterArgument,

    /// <summary>The start of a body line, where a block (a snippet) can go.</summary>
    BodyLineStart,
}

/// <summary>
/// The completion context at an offset: its kind and the range the completion replaces (<see cref="From"/> to
/// <see cref="To"/>, the cursor), found from the text before the cursor only, so it works on text that doesn't parse.
/// </summary>
internal sealed record CompletionContext(CompletionContextKind Kind, int From, int To)
{
    public static CompletionContext None(int offset) => new(CompletionContextKind.None, offset, offset);

    /// <summary>The text being completed (from <see cref="From"/> to the cursor).</summary>
    public string Prefix { get; init; } = string.Empty;

    /// <summary>The front matter sections around the cursor, outermost first (<c>["theme"]</c>, <c>["data", "customer"]</c>).</summary>
    public IReadOnlyList<string> Section { get; init; } = [];

    /// <summary>The front matter key, the directive name (lowercase) or the filter name.</summary>
    public string? Name { get; init; }

    /// <summary>The directive attribute whose value is completed.</summary>
    public string? Attribute { get; init; }

    /// <summary>The attributes already on the directive line.</summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>
    /// A path's complete segments before the one being typed (<c>["customer"]</c> for <c>customer.na</c>); for a
    /// filter, all segments of the path it formats.
    /// </summary>
    public IReadOnlyList<string> Segments { get; init; } = [];

    /// <summary>The 0-based line of the cursor.</summary>
    public int Line { get; init; }

    /// <summary>Whether the cursor is in the front matter.</summary>
    public bool InFrontMatter { get; init; }
}

/// <summary>Finds the <see cref="CompletionContext"/> at an offset of a template that may be half-typed.</summary>
internal static class CompletionContextFinder
{
    /// <summary>
    /// The context at <paramref name="offset"/>. <paramref name="requested"/>: the user asked for completions
    /// (Ctrl+Space) rather than typing, so a bare <c>:::</c> closing an open directive still offers the directive names.
    /// </summary>
    public static CompletionContext Find(string text, int offset, bool requested = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        offset = Math.Clamp(offset, 0, text.Length);

        var lineStart = offset == 0 ? 0 : text.LastIndexOf('\n', offset - 1) + 1;
        var before = text[lineStart..offset];
        var lines = TemplateText.Lines(text);
        var line = CountNewlines(text, lineStart);
        var inFrontMatter = TemplateText.IsInFrontMatter(lines, line);

        // A placeholder can be anywhere: in the body, in a directive's attribute, in a front matter value.
        if (Placeholder(before, offset) is { } placeholder)
        {
            return placeholder with { Line = line, InFrontMatter = inFrontMatter };
        }

        if (inFrontMatter)
        {
            return FrontMatter(lines, line, before, offset);
        }

        var frontMatterEnd = TemplateText.FrontMatterEnd(lines);
        if (frontMatterEnd >= 0 && (line == 0 || line == frontMatterEnd))
        {
            return CompletionContext.None(offset);
        }

        if (before.StartsWith(":::", StringComparison.Ordinal))
        {
            // A bare ':::' under an open directive closes it: while typing no names, so Enter ends the line; on request
            // the names (the line still closes the directive when none is picked).
            if (!requested && before.Length == 3 && HasOpenDirective(lines, line, frontMatterEnd))
            {
                return CompletionContext.None(offset) with { Line = line };
            }

            return Directive(before[3..], offset) with { Line = line };
        }

        if (before.All(IsNameChar))
        {
            return new CompletionContext(CompletionContextKind.BodyLineStart, lineStart, offset) { Prefix = before, Line = line };
        }

        return CompletionContext.None(offset);
    }

    // Whether a directive opened above the line is still open: closing ':::' lines and openings are paired upwards.
    private static bool HasOpenDirective(IReadOnlyList<string> lines, int line, int frontMatterEnd)
    {
        var closings = 0;
        for (var i = Math.Min(line, lines.Count) - 1; i > frontMatterEnd; i--)
        {
            var text = lines[i].TrimEnd();
            if (!text.StartsWith(":::", StringComparison.Ordinal))
            {
                continue;
            }

            if (text.Length == 3)
            {
                closings++;
            }
            else if (closings == 0)
            {
                return true;
            }
            else
            {
                closings--;
            }
        }

        return false;
    }

    private static CompletionContext? Placeholder(string before, int offset)
    {
        var open = before.LastIndexOf("{{", StringComparison.Ordinal);
        if (open < 0 || before.IndexOf("}}", open, StringComparison.Ordinal) >= 0)
        {
            return null;
        }

        var inner = before[(open + 2)..];
        var pipe = inner.LastIndexOf('|');
        if (pipe >= 0)
        {
            var filter = inner[(pipe + 1)..];
            var colon = filter.IndexOf(':', StringComparison.Ordinal);
            if (colon >= 0)
            {
                var argument = filter[(colon + 1)..].TrimStart();
                if (argument.StartsWith('"') || argument.StartsWith('\''))
                {
                    argument = argument[1..];
                }

                return new CompletionContext(CompletionContextKind.FilterArgument, offset - argument.Length, offset)
                {
                    Prefix = argument,
                    Name = filter[..colon].Trim().ToLowerInvariant(),
                };
            }

            var name = filter.TrimStart();
            return name.All(char.IsAsciiLetter)
                ? new CompletionContext(CompletionContextKind.Filter, offset - name.Length, offset)
                {
                    Prefix = name,
                    Segments = inner[..inner.IndexOf('|', StringComparison.Ordinal)].Trim().Split('.'),
                }
                : CompletionContext.None(offset);
        }

        return PathContext(inner.TrimStart(), offset);
    }

    private static CompletionContext PathContext(string path, int offset)
    {
        if (!path.All(c => IsNameChar(c) || c == '.'))
        {
            return CompletionContext.None(offset);
        }

        var dot = path.LastIndexOf('.');
        var partial = path[(dot + 1)..];
        return new CompletionContext(CompletionContextKind.Path, offset - partial.Length, offset)
        {
            Prefix = partial,
            Segments = dot < 0 ? [] : path[..dot].Split('.'),
        };
    }

    private static CompletionContext FrontMatter(IReadOnlyList<string> lines, int line, string before, int offset)
    {
        var indent = before.Length - before.TrimStart(' ').Length;
        var content = before[indent..];
        if (content.StartsWith('#') || before.Contains('\t', StringComparison.Ordinal))
        {
            return CompletionContext.None(offset) with { InFrontMatter = true, Line = line };
        }

        if ((indent > 0 || content.StartsWith('-')) && TemplateText.IsInChecks(lines, line))
        {
            return Check(content, offset) with { Line = line, InFrontMatter = true };
        }

        var section = TemplateText.SectionAt(lines, line, indent);
        var colon = content.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            return content.All(IsNameChar) || content.All(c => IsNameChar(c) || c is '[' or ']' or '?')
                ? new CompletionContext(CompletionContextKind.FrontMatterKey, offset - content.Length, offset)
                {
                    Prefix = content,
                    Section = section,
                    Line = line,
                    InFrontMatter = true,
                }
                : CompletionContext.None(offset) with { InFrontMatter = true, Line = line };
        }

        var value = content[(colon + 1)..].TrimStart();
        if (value.StartsWith('"') || value.StartsWith('\''))
        {
            value = value[1..];
        }

        return new CompletionContext(CompletionContextKind.FrontMatterValue, offset - value.Length, offset)
        {
            Prefix = value,
            Name = content[..colon].Trim(),
            Section = section,
            Line = line,
            InFrontMatter = true,
        };
    }

    // A line of the checks section: '- kind: value', 'name: ...' or 'when: ...'; values are scalars, flow maps
    // ('{ field: total, page: last }') or flow lists ('[OVERFLOW]'). Sections: ["checks"] for a check's keys and values,
    // ["checks", key] inside a flow map or list of that key.
    private static CompletionContext Check(string content, int offset)
    {
        if (content.StartsWith('-'))
        {
            content = content[1..].TrimStart(' ');
        }

        var colon = content.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            return content.All(IsNameChar)
                ? new CompletionContext(CompletionContextKind.FrontMatterKey, offset - content.Length, offset)
                {
                    Prefix = content,
                    Section = ["checks"],
                }
                : CompletionContext.None(offset);
        }

        var key = content[..colon].Trim();
        var value = content[(colon + 1)..].TrimStart();
        // Flow collections don't nest, so the first brace or bracket opens one ('[' also appears in 'lines[].amount').
        var open = value.IndexOfAny(['{', '[']);
        if (open < 0)
        {
            if (value.StartsWith("not ", StringComparison.Ordinal))
            {
                value = value[4..].TrimStart();
            }

            return key == "when"
                ? CheckPath(value, offset)
                : new CompletionContext(CompletionContextKind.FrontMatterValue, offset - value.Length, offset)
                {
                    Prefix = value,
                    Name = key,
                    Section = ["checks"],
                };
        }

        var inner = value[(open + 1)..];
        var closed = value[open] == '{'
            ? inner.Contains('}')
            : inner.Count(c => c == ']') > inner.Count(c => c == '[');
        if (closed)
        {
            return CompletionContext.None(offset);
        }

        var item = inner[(inner.LastIndexOf(',') + 1)..].TrimStart();
        if (item.StartsWith('"') || item.StartsWith('\''))
        {
            item = item[1..];
        }

        if (value[open] == '[')
        {
            return key == "shown"
                ? CheckPath(item, offset)
                : new CompletionContext(CompletionContextKind.FrontMatterValue, offset - item.Length, offset)
                {
                    Prefix = item,
                    Name = key,
                    Section = ["checks", key],
                };
        }

        var itemColon = item.IndexOf(':', StringComparison.Ordinal);
        if (itemColon < 0)
        {
            return item.All(IsNameChar)
                ? new CompletionContext(CompletionContextKind.FrontMatterKey, offset - item.Length, offset)
                {
                    Prefix = item,
                    Section = ["checks", key],
                }
                : CompletionContext.None(offset);
        }

        var itemKey = item[..itemColon].Trim();
        var itemValue = item[(itemColon + 1)..].TrimStart();
        if (itemValue.StartsWith('"') || itemValue.StartsWith('\''))
        {
            itemValue = itemValue[1..];
        }

        return itemKey is "field" or "count"
            ? CheckPath(itemValue, offset)
            : new CompletionContext(CompletionContextKind.FrontMatterValue, offset - itemValue.Length, offset)
            {
                Prefix = itemValue,
                Name = itemKey,
                Section = ["checks", key],
            };
    }

    // A check's field path: 'items[].amount' looks up 'amount' in the items' fields (an index segment '0').
    private static CompletionContext CheckPath(string path, int offset)
    {
        if (!path.All(c => IsNameChar(c) || c is '.' or '[' or ']'))
        {
            return CompletionContext.None(offset);
        }

        var dot = path.LastIndexOf('.');
        var partial = path[(dot + 1)..];
        if (!partial.All(IsNameChar))
        {
            return CompletionContext.None(offset);
        }

        var segments = new List<string>();
        foreach (var segment in dot < 0 ? [] : path[..dot].Split('.'))
        {
            var bracket = segment.IndexOf('[', StringComparison.Ordinal);
            segments.Add(bracket < 0 ? segment : segment[..bracket]);
            for (var i = bracket; i >= 0; i = segment.IndexOf('[', i + 1))
            {
                segments.Add("0");
            }
        }

        return new CompletionContext(CompletionContextKind.Path, offset - partial.Length, offset)
        {
            Prefix = partial,
            Segments = segments,
        };
    }

    private static CompletionContext Directive(string rest, int offset)
    {
        var nameLength = 0;
        while (nameLength < rest.Length && !char.IsWhiteSpace(rest[nameLength]))
        {
            nameLength++;
        }

        if (nameLength == rest.Length)
        {
            return rest.All(char.IsAsciiLetter)
                ? new CompletionContext(CompletionContextKind.DirectiveName, offset - rest.Length, offset) { Prefix = rest }
                : CompletionContext.None(offset);
        }

        var name = rest[..nameLength].ToLowerInvariant();
        var arguments = rest[nameLength..];

        // The token at the cursor starts after the last space outside quotes.
        var tokenStart = 0;
        char? quote = null;
        var names = new List<string>();
        for (var i = 0; i < arguments.Length; i++)
        {
            var c = arguments[i];
            if (quote is not null)
            {
                quote = c == quote ? null : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (char.IsWhiteSpace(c))
            {
                AddAttributeName(arguments[tokenStart..i], names);
                tokenStart = i + 1;
            }
        }

        var token = arguments[tokenStart..];
        var equals = token.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0)
        {
            return token.All(IsNameChar)
                ? new CompletionContext(CompletionContextKind.DirectiveAttribute, offset - token.Length, offset)
                {
                    Prefix = token,
                    Name = name,
                    Attributes = names,
                }
                : CompletionContext.None(offset);
        }

        var attribute = token[..equals];
        var value = token[(equals + 1)..];
        if (value.StartsWith('"') || value.StartsWith('\''))
        {
            value = value[1..];
        }

        if (attribute == "rowsFrom" || (name == "each" && attribute == "from") || (name == "if" && attribute == "condition"))
        {
            // A condition may be negated: 'not field' or '!field'.
            if (value.StartsWith("not ", StringComparison.Ordinal))
            {
                value = value[4..].TrimStart();
            }
            else if (value.StartsWith('!'))
            {
                value = value[1..].TrimStart();
            }

            return PathContext(value, offset) with { Name = name, Attribute = attribute, Attributes = names };
        }

        return new CompletionContext(CompletionContextKind.DirectiveAttributeValue, offset - value.Length, offset)
        {
            Prefix = value,
            Name = name,
            Attribute = attribute,
            Attributes = names,
        };
    }

    private static void AddAttributeName(string token, List<string> names)
    {
        var equals = token.IndexOf('=', StringComparison.Ordinal);
        if (equals > 0)
        {
            names.Add(token[..equals]);
        }
    }

    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';

    private static int CountNewlines(string text, int end)
    {
        var count = 0;
        for (var i = 0; i < end; i++)
        {
            if (text[i] == '\n')
            {
                count++;
            }
        }

        return count;
    }
}

/// <summary>Line-level reading of a template's text, for the language service: front matter bounds and sections.</summary>
internal static class TemplateText
{
    /// <summary>The lines, split at <c>\n</c>, without a trailing <c>\r</c>.</summary>
    public static IReadOnlyList<string> Lines(string text) =>
        [.. text.Split('\n').Select(line => line.TrimEnd('\r'))];

    /// <summary>
    /// The 0-based line of the closing <c>---</c> of the front matter; the line count when it isn't closed yet; -1
    /// without front matter.
    /// </summary>
    public static int FrontMatterEnd(IReadOnlyList<string> lines)
    {
        if (lines.Count == 0 || lines[0].TrimStart('﻿') != "---")
        {
            return -1;
        }

        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i] == "---")
            {
                return i;
            }
        }

        return lines.Count;
    }

    public static bool IsInFrontMatter(IReadOnlyList<string> lines, int line) => line > 0 && line < FrontMatterEnd(lines);

    /// <summary>Whether a front matter line is in the <c>checks:</c> section: the top-level key above it is <c>checks:</c>.</summary>
    public static bool IsInChecks(IReadOnlyList<string> lines, int line)
    {
        for (var i = Math.Min(line, lines.Count) - 1; i > 0; i--)
        {
            var text = lines[i];
            if (text.Trim().Length == 0 || text[0] is ' ' or '#' || text == "-" || text.StartsWith("- ", StringComparison.Ordinal))
            {
                continue;
            }

            return Services.MarkdownTemplateParser.IsSection(text.Trim(), "checks") && text.TrimEnd().EndsWith(':');
        }

        return false;
    }

    /// <summary>The sections that enclose a line at <paramref name="indent"/>, outermost first.</summary>
    public static IReadOnlyList<string> SectionAt(IReadOnlyList<string> lines, int line, int indent)
    {
        var section = new List<string>();
        for (var i = line - 1; i > 0 && indent > 0; i--)
        {
            var text = lines[i];
            var trimmed = text.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            var lineIndent = text.Length - text.TrimStart(' ').Length;
            if (lineIndent >= indent)
            {
                continue;
            }

            if (!trimmed.EndsWith(':'))
            {
                break;
            }

            section.Insert(0, trimmed[..^1].Trim());
            indent = lineIndent;
        }

        return section;
    }
}
