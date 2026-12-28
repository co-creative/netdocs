using System.Text.RegularExpressions;

namespace Net.Code.Pdf.Templating.Markdown;

/// <summary>
/// Parses the inline content of paragraphs, headings and table cells as CommonMark 0.31.2 specifies: a delimiter
/// stack for emphasis (the "process emphasis" procedure of the specification's appendix) and a bracket stack for
/// links and images.
/// </summary>
internal sealed partial class MdInlineParser
{
    private const string Whitespace = @"[ \t\n\r\f\v]";
    private const string TagName = "[A-Za-z][A-Za-z0-9-]*";
    private const string AttributeName = "[a-zA-Z_:][a-zA-Z0-9:._-]*";
    private const string UnquotedValue = "[^\"'=<>`\\x00-\\x20]+";
    private const string AttributeValue = "(?:" + UnquotedValue + "|'[^']*'|\"[^\"]*\")";
    private const string AttributeValueSpec = "(?:" + Whitespace + "*=" + Whitespace + "*" + AttributeValue + ")";
    private const string Attribute = "(?:" + Whitespace + "+" + AttributeName + AttributeValueSpec + "?)";
    public const string OpenTag = "<" + TagName + Attribute + "*" + Whitespace + "*/?>";
    public const string CloseTag = "</" + TagName + Whitespace + "*>";
    private const string HtmlComment = "<!-->|<!--->|<!--[\\s\\S]*?-->";
    private const string ProcessingInstruction = "[<][?][\\s\\S]*?[?][>]";
    private const string Declaration = "<![A-Za-z]+[^>]*>";
    private const string Cdata = "<!\\[CDATA\\[[\\s\\S]*?\\]\\]>";

    private readonly Dictionary<string, (string Destination, string Title, string RawTitle)> _references;
    private readonly List<MdUnresolvedReference>? _unresolved;

    // The labels of the defined footnotes (case-insensitive); a [^label] with another label stays text.
    private IReadOnlySet<string> _footnotes = new HashSet<string>();

    // Openers ('[' positions) of a label already reported as part of a full reference ([text][label]).
    private readonly HashSet<int> _reportedLabels = [];
    private string _subject = string.Empty;
    private int _position;
    private int _line;
    private Delimiter? _delimiters;
    private Bracket? _brackets;

    private MdInlineParser(
        Dictionary<string, (string Destination, string Title, string RawTitle)> references,
        List<MdUnresolvedReference>? unresolved = null)
    {
        _references = references;
        _unresolved = unresolved;
    }

    /// <summary>
    /// Parses the inline content of every paragraph, heading and table cell of the document. With
    /// <paramref name="unresolved"/>, collects the brackets that looked like a link reference (<c>[text]</c>,
    /// <c>[text][label]</c>, <c>[text][]</c>) but have no definition, so they print as text.
    /// </summary>
    public static void ParseAll(
        MdNode document,
        Dictionary<string, (string Destination, string Title, string RawTitle)> references,
        List<MdUnresolvedReference>? unresolved = null,
        IReadOnlySet<string>? footnotes = null)
    {
        var parser = new MdInlineParser(references, unresolved) { _footnotes = footnotes ?? new HashSet<string>() };
        foreach (var block in document.Descendants().Where(node => node.Kind is MdKind.Paragraph or MdKind.Heading or MdKind.TableCell).ToList())
        {
            parser.Parse(block);
        }
    }

    /// <summary>
    /// Parses a link reference definition at the start of <paramref name="text"/> into <paramref name="references"/>
    /// (the first definition of a label wins); returns the number of characters it used, or 0.
    /// </summary>
    public static int ParseReference(string text, Dictionary<string, (string Destination, string Title, string RawTitle)> references)
    {
        var parser = new MdInlineParser(references) { _subject = text };
        return parser.ParseReference();
    }

    private void Parse(MdNode block)
    {
        _reportedLabels.Clear();
        _subject = block.Content.ToString().Trim(' ', '\t', '\n', '\r');
        _position = 0;
        _line = block.StartLine;
        _delimiters = null;
        _brackets = null;
        while (ParseInline(block))
        {
        }

        block.Content.Clear();
        ProcessEmphasis(null);
    }

    private bool ParseInline(MdNode block)
    {
        if (_position >= _subject.Length)
        {
            return false;
        }

        var c = _subject[_position];
        var handled = c switch
        {
            '\n' => ParseNewline(block),
            '\\' => ParseBackslash(block),
            '`' => ParseBackticks(block),
            '*' or '_' => HandleDelimiter(c, block),
            '[' => ParseFootnoteReference(block) || ParseOpenBracket(block),
            '!' => ParseBang(block),
            ']' => ParseCloseBracket(block),
            '<' => ParseAutolink(block) || ParseHtmlTag(block),
            '&' => ParseEntity(block),
            _ => ParseString(block),
        };

        if (!handled)
        {
            _position++;
            Append(block, Text(c.ToString()));
        }

        return true;
    }

    private MdNode Text(string literal) => MdNode.Text(literal, _line);

    // [^label] with a defined label (an extension, as on GitHub): the label is anything up to ']' without spaces.
    private bool ParseFootnoteReference(MdNode block)
    {
        if (FootnoteLabel() is not { } label)
        {
            return false;
        }

        _position += label.Length + 3;
        Append(block, new MdNode(MdKind.FootnoteReference, _line) { Literal = label });
        return true;
    }

    // The label of the footnote reference at the position, or null when there is none.
    private string? FootnoteLabel()
    {
        if (_footnotes.Count == 0 || _position + 2 >= _subject.Length || _subject[_position] != '[' || _subject[_position + 1] != '^')
        {
            return null;
        }

        var close = _subject.IndexOf(']', _position + 2);
        if (close < 0)
        {
            return null;
        }

        var label = _subject[(_position + 2)..close];
        return label.Length == 0 || label.Any(char.IsWhiteSpace) || !_footnotes.Contains(label) ? null : label;
    }

    private static void Append(MdNode block, MdNode node) => block.AppendChild(node);

    private char Peek() => _position < _subject.Length ? _subject[_position] : '\0';

    private string? Match(Regex regex)
    {
        var match = regex.Match(_subject, _position);
        if (!match.Success)
        {
            return null;
        }

        _position = match.Index + match.Length;
        return match.Value;
    }

    private bool ParseNewline(MdNode block)
    {
        _position++;
        if (block.LastChild is { Kind: MdKind.Text, Literal: { } literal } last && literal.EndsWith(' '))
        {
            var hardBreak = literal.Length >= 2 && literal[^2] == ' ';
            last.Literal = literal.TrimEnd(' ');
            Append(block, new MdNode(hardBreak ? MdKind.LineBreak : MdKind.SoftBreak, _line));
        }
        else
        {
            Append(block, new MdNode(MdKind.SoftBreak, _line));
        }

        // Leading spaces of the next line are dropped.
        while (_position < _subject.Length && _subject[_position] == ' ')
        {
            _position++;
        }

        _line++;
        return true;
    }

    private bool ParseBackslash(MdNode block)
    {
        _position++;
        if (Peek() == '\n')
        {
            _position++;
            Append(block, new MdNode(MdKind.LineBreak, _line));
            _line++;
        }
        else if (_position < _subject.Length && Escapable().IsMatch(_subject, _position))
        {
            Append(block, Text(_subject[_position].ToString()));
            _position++;
        }
        else
        {
            Append(block, Text("\\"));
        }

        return true;
    }

    private bool ParseBackticks(MdNode block)
    {
        var ticks = Match(TicksHere());
        if (ticks is null)
        {
            return false;
        }

        var afterOpenTicks = _position;
        while (Match(Ticks()) is { } closing)
        {
            if (closing.Length == ticks.Length)
            {
                var contents = _subject[afterOpenTicks..(_position - ticks.Length)].Replace('\n', ' ');
                var strip = contents.Length > 0 && contents.Any(c => c != ' ') && contents[0] == ' ' && contents[^1] == ' ';
                Append(block, new MdNode(MdKind.Code, _line) { Literal = strip ? contents[1..^1] : contents });
                _line += _subject[afterOpenTicks.._position].Count(c => c == '\n');
                return true;
            }
        }

        // No closing run of the same length: the ticks are literal.
        _position = afterOpenTicks;
        Append(block, Text(ticks));
        return true;
    }

    private bool ParseAutolink(MdNode block)
    {
        if (Match(EmailAutolink()) is { } email)
        {
            var address = email[1..^1];
            var link = new MdNode(MdKind.Link, _line) { Destination = "mailto:" + address, Title = string.Empty };
            link.AppendChild(Text(address));
            Append(block, link);
            return true;
        }

        if (Match(Autolink()) is { } uri)
        {
            var destination = uri[1..^1];
            var link = new MdNode(MdKind.Link, _line) { Destination = destination, Title = string.Empty };
            link.AppendChild(Text(destination));
            Append(block, link);
            return true;
        }

        return false;
    }

    private bool ParseHtmlTag(MdNode block)
    {
        if (Match(HtmlTag()) is not { } html)
        {
            return false;
        }

        Append(block, new MdNode(MdKind.HtmlInline, _line) { Literal = html });
        _line += html.Count(c => c == '\n');
        return true;
    }

    private bool ParseEntity(MdNode block)
    {
        if (Match(EntityHere()) is not { } entity)
        {
            return false;
        }

        Append(block, Text(MdText.DecodeEntity(entity)));
        return true;
    }

    private bool ParseString(MdNode block)
    {
        if (Match(MainText()) is not { } text)
        {
            return false;
        }

        Append(block, Text(text));
        return true;
    }

    // --- Emphasis ---

    private sealed class Delimiter
    {
        public char Char { get; init; }

        public int Count { get; set; }

        public int OriginalCount { get; init; }

        public required MdNode Node { get; init; }

        public Delimiter? Previous { get; set; }

        public Delimiter? Next { get; set; }

        public bool CanOpen { get; init; }

        public bool CanClose { get; init; }
    }

    private (int Count, bool CanOpen, bool CanClose)? ScanDelimiters(char c)
    {
        var start = _position;
        var count = 0;
        while (Peek() == c)
        {
            count++;
            _position++;
        }

        if (count == 0)
        {
            return null;
        }

        var before = start == 0 ? '\n' : MdText.CodePointBefore(_subject, start);
        var after = _position >= _subject.Length ? '\n' : MdText.CodePointAt(_subject, _position);
        var afterIsWhitespace = MdText.IsUnicodeWhitespace(after);
        var afterIsPunctuation = MdText.IsUnicodePunctuation(after);
        var beforeIsWhitespace = MdText.IsUnicodeWhitespace(before);
        var beforeIsPunctuation = MdText.IsUnicodePunctuation(before);
        var leftFlanking = !afterIsWhitespace && (!afterIsPunctuation || beforeIsWhitespace || beforeIsPunctuation);
        var rightFlanking = !beforeIsWhitespace && (!beforeIsPunctuation || afterIsWhitespace || afterIsPunctuation);

        bool canOpen, canClose;
        if (c == '_')
        {
            canOpen = leftFlanking && (!rightFlanking || beforeIsPunctuation);
            canClose = rightFlanking && (!leftFlanking || afterIsPunctuation);
        }
        else
        {
            canOpen = leftFlanking;
            canClose = rightFlanking;
        }

        _position = start;
        return (count, canOpen, canClose);
    }

    private bool HandleDelimiter(char c, MdNode block)
    {
        if (ScanDelimiters(c) is not { } scan)
        {
            return false;
        }

        var start = _position;
        _position += scan.Count;
        var node = Text(_subject[start.._position]);
        Append(block, node);
        if (scan.CanOpen || scan.CanClose)
        {
            _delimiters = new Delimiter
            {
                Char = c,
                Count = scan.Count,
                OriginalCount = scan.Count,
                Node = node,
                Previous = _delimiters,
                CanOpen = scan.CanOpen,
                CanClose = scan.CanClose,
            };
            if (_delimiters.Previous is not null)
            {
                _delimiters.Previous.Next = _delimiters;
            }
        }

        return true;
    }

    private void RemoveDelimiter(Delimiter delimiter)
    {
        if (delimiter.Previous is not null)
        {
            delimiter.Previous.Next = delimiter.Next;
        }

        if (delimiter.Next is null)
        {
            _delimiters = delimiter.Previous;
        }
        else
        {
            delimiter.Next.Previous = delimiter.Previous;
        }
    }

    private static void RemoveDelimitersBetween(Delimiter bottom, Delimiter top)
    {
        if (bottom.Next != top)
        {
            bottom.Next = top;
            top.Previous = bottom;
        }
    }

    private void ProcessEmphasis(Delimiter? stackBottom)
    {
        // The lowest opener to look at, per delimiter character, closer-can-open and length modulo 3.
        var openersBottom = new Delimiter?[12];
        Array.Fill(openersBottom, stackBottom);

        var closer = _delimiters;
        while (closer is not null && closer.Previous != stackBottom)
        {
            closer = closer.Previous;
        }

        while (closer is not null)
        {
            if (!closer.CanClose)
            {
                closer = closer.Next;
                continue;
            }

            var bottomIndex = (closer.Char == '_' ? 0 : 6) + (closer.CanOpen ? 3 : 0) + (closer.OriginalCount % 3);
            var opener = closer.Previous;
            var openerFound = false;
            while (opener is not null && opener != stackBottom && opener != openersBottom[bottomIndex])
            {
                var oddMatch = (closer.CanOpen || opener.CanClose) && closer.OriginalCount % 3 != 0
                    && (opener.OriginalCount + closer.OriginalCount) % 3 == 0;
                if (opener.Char == closer.Char && opener.CanOpen && !oddMatch)
                {
                    openerFound = true;
                    break;
                }

                opener = opener.Previous;
            }

            var oldCloser = closer;
            if (openerFound)
            {
                var used = closer.Count >= 2 && opener!.Count >= 2 ? 2 : 1;
                var openerNode = opener!.Node;
                var closerNode = closer.Node;
                opener.Count -= used;
                closer.Count -= used;
                openerNode.Literal = openerNode.Literal![..^used];
                closerNode.Literal = closerNode.Literal![..^used];

                var emphasis = new MdNode(used == 1 ? MdKind.Emphasis : MdKind.Strong, openerNode.StartLine);
                var node = openerNode.Next;
                while (node is not null && node != closerNode)
                {
                    var next = node.Next;
                    emphasis.AppendChild(node);
                    node = next;
                }

                openerNode.InsertAfter(emphasis);
                RemoveDelimitersBetween(opener, closer);
                if (opener.Count == 0)
                {
                    openerNode.Unlink();
                    RemoveDelimiter(opener);
                }

                if (closer.Count == 0)
                {
                    closerNode.Unlink();
                    var next = closer.Next;
                    RemoveDelimiter(closer);
                    closer = next;
                }
            }
            else
            {
                closer = closer.Next;
                openersBottom[bottomIndex] = oldCloser.Previous;
                if (!oldCloser.CanOpen)
                {
                    RemoveDelimiter(oldCloser);
                }
            }
        }

        while (_delimiters is not null && _delimiters != stackBottom)
        {
            RemoveDelimiter(_delimiters);
        }
    }

    // --- Links and images ---

    private sealed class Bracket
    {
        public required MdNode Node { get; init; }

        public Bracket? Previous { get; init; }

        public Delimiter? PreviousDelimiter { get; init; }

        public int Index { get; init; }

        public bool Image { get; init; }

        public bool Active { get; set; } = true;

        public bool BracketAfter { get; set; }
    }

    private void AddBracket(MdNode node, int index, bool image)
    {
        if (_brackets is not null)
        {
            _brackets.BracketAfter = true;
        }

        _brackets = new Bracket { Node = node, Previous = _brackets, PreviousDelimiter = _delimiters, Index = index, Image = image };
    }

    private bool ParseOpenBracket(MdNode block)
    {
        var start = _position;
        _position++;
        var node = Text("[");
        Append(block, node);
        AddBracket(node, start, image: false);
        return true;
    }

    private bool ParseBang(MdNode block)
    {
        var start = _position;
        _position++;

        // "wonderful![^note]" ends in an exclamation mark and a footnote (as on GitHub), unless an address makes it an image.
        var isNote = FootnoteLabel() is { } label && _subject.ElementAtOrDefault(_position + label.Length + 3) != '(';
        if (Peek() == '[' && !isNote)
        {
            _position++;
            var node = Text("![");
            Append(block, node);
            AddBracket(node, start + 1, image: true);
        }
        else
        {
            Append(block, Text("!"));
        }

        return true;
    }

    private bool ParseCloseBracket(MdNode block)
    {
        _position++;
        var start = _position;
        var opener = _brackets;
        if (opener is null)
        {
            Append(block, Text("]"));
            return true;
        }

        if (!opener.Active)
        {
            Append(block, Text("]"));
            _brackets = opener.Previous;
            return true;
        }

        string? destination = null;
        string? title = null;
        string? rawTitle = null;
        var matched = false;
        var saved = _position;

        // An inline link: ( destination "title" ).
        if (Peek() == '(')
        {
            _position++;
            SkipSpacesAndNewline();
            if (ParseLinkDestination() is { } inlineDestination)
            {
                destination = inlineDestination;
                SkipSpacesAndNewline();
                if (_position > 0 && WhitespaceChar().IsMatch(_subject[_position - 1].ToString()))
                {
                    title = ParseLinkTitle(out rawTitle);
                }

                SkipSpacesAndNewline();
                if (Peek() == ')')
                {
                    _position++;
                    matched = true;
                }
            }

            if (!matched)
            {
                _position = saved;
                destination = null;
                title = null;
                rawTitle = null;
            }
        }

        // A reference link: full [label], collapsed [] or shortcut.
        if (!matched)
        {
            var beforeLabel = _position;
            var length = ParseLinkLabel();
            string? label = null;
            if (length > 2)
            {
                label = _subject.Substring(beforeLabel, length);
            }
            else if (!opener.BracketAfter)
            {
                label = _subject[opener.Index..start];
            }

            if (length == 0)
            {
                _position = saved;
            }

            if (label is not null && _references.TryGetValue(MdText.NormalizeLabel(label), out var reference))
            {
                destination = reference.Destination;
                title = reference.Title;
                rawTitle = reference.RawTitle;
                matched = true;
            }
            else if (label is not null)
            {
                ReportUnresolved(opener, label, length > 2 ? beforeLabel : -1, length > 0 ? beforeLabel + length : start);
            }
        }

        if (!matched)
        {
            _brackets = opener.Previous;
            _position = start;
            Append(block, Text("]"));
            return true;
        }

        var link = new MdNode(opener.Image ? MdKind.Image : MdKind.Link, opener.Node.StartLine)
        {
            Destination = destination,
            Title = title ?? string.Empty,
        };
        var node = opener.Node.Next;
        while (node is not null)
        {
            var next = node.Next;
            link.AppendChild(node);
            node = next;
        }

        // The title of an image prints as its caption, so it is inline Markdown itself.
        if (opener.Image && !string.IsNullOrWhiteSpace(rawTitle))
        {
            link.Caption = new MdNode(MdKind.Paragraph, opener.Node.StartLine);
            link.Caption.Content.Append(rawTitle);
            new MdInlineParser(_references, _unresolved) { _footnotes = _footnotes }.Parse(link.Caption);
        }

        Append(block, link);
        ProcessEmphasis(opener.PreviousDelimiter);
        _brackets = opener.Previous;
        opener.Node.Unlink();

        // No links in links: earlier link openers can't make links any more.
        if (!opener.Image)
        {
            for (var earlier = _brackets; earlier is not null; earlier = earlier.Previous)
            {
                if (!earlier.Image)
                {
                    earlier.Active = false;
                }
            }
        }

        return true;
    }

    // A bracket pair that looked like a reference but has no definition. A full reference's own label ([label] of
    // [text][label]) is parsed again as a shortcut once this one fails; it is reported once, with the whole text.
    private void ReportUnresolved(Bracket opener, string label, int labelStart, int end)
    {
        if (_unresolved is null || MdText.NormalizeLabel(label).Length == 0 || _reportedLabels.Contains(opener.Index))
        {
            return;
        }

        if (labelStart >= 0)
        {
            _reportedLabels.Add(labelStart);
        }

        var textStart = opener.Image ? opener.Index - 1 : opener.Index;
        _unresolved.Add(new MdUnresolvedReference(opener.Node.StartLine, _subject[textStart..end], opener.Image));
    }

    private void SkipSpacesAndNewline() => Match(SpacesAndNewline());

    // The title without its quotes; <paramref name="raw"/> is it as written, its escapes still in.
    private string? ParseLinkTitle(out string? raw)
    {
        raw = Match(LinkTitle())?[1..^1];
        return raw is null ? null : MdText.Unescape(raw);
    }

    private string? ParseLinkDestination()
    {
        if (Match(LinkDestinationBraces()) is { } braced)
        {
            return MdText.Unescape(braced[1..^1]);
        }

        if (Peek() == '<')
        {
            return null;
        }

        var start = _position;
        var openParens = 0;
        while (_position < _subject.Length)
        {
            var c = _subject[_position];
            if (c == '\\' && _position + 1 < _subject.Length && Escapable().IsMatch(_subject, _position + 1))
            {
                _position += 2;
            }
            else if (c == '(')
            {
                _position++;
                openParens++;
            }
            else if (c == ')')
            {
                if (openParens < 1)
                {
                    break;
                }

                _position++;
                openParens--;
            }
            else if (c <= ' ' || c == '\x7f')
            {
                break;
            }
            else
            {
                _position++;
            }
        }

        if ((_position == start && Peek() != ')') || openParens != 0)
        {
            _position = start;
            return null;
        }

        return MdText.Unescape(_subject[start.._position]);
    }

    private int ParseLinkLabel()
    {
        var label = Match(LinkLabel());
        return label is null || label.Length > 1001 ? 0 : label.Length;
    }

    private int ParseReference()
    {
        var start = _position;
        var length = ParseLinkLabel();
        if (length == 0)
        {
            return 0;
        }

        var rawLabel = _subject[..length];
        if (Peek() != ':')
        {
            _position = start;
            return 0;
        }

        _position++;
        SkipSpacesAndNewline();
        var destination = ParseLinkDestination();
        if (destination is null)
        {
            _position = start;
            return 0;
        }

        var beforeTitle = _position;
        SkipSpacesAndNewline();
        string? title = null;
        string? rawTitle = null;
        if (_position != beforeTitle)
        {
            title = ParseLinkTitle(out rawTitle);
        }

        if (title is null)
        {
            _position = beforeTitle;
        }

        var atLineEnd = Match(SpaceAtEndOfLine()) is not null;
        if (!atLineEnd && title is not null)
        {
            // The title isn't followed by the end of the line: try the definition without it.
            title = null;
            _position = beforeTitle;
            atLineEnd = Match(SpaceAtEndOfLine()) is not null;
        }

        if (!atLineEnd)
        {
            _position = start;
            return 0;
        }

        var label = MdText.NormalizeLabel(rawLabel);
        if (label.Length == 0)
        {
            _position = start;
            return 0;
        }

        _references.TryAdd(label, (destination, title ?? string.Empty, title is null ? string.Empty : rawTitle!));
        return _position - start;
    }

    [GeneratedRegex(@"\G" + MdText.Escapable)]
    private static partial Regex Escapable();

    [GeneratedRegex(@"\G`+")]
    private static partial Regex TicksHere();

    [GeneratedRegex("`+")]
    private static partial Regex Ticks();

    [GeneratedRegex(@"\G<([a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*)>")]
    private static partial Regex EmailAutolink();

    [GeneratedRegex(@"\G<[A-Za-z][A-Za-z0-9.+-]{1,31}:[^<>\x00-\x20]*>")]
    private static partial Regex Autolink();

    [GeneratedRegex(@"\G(?:" + OpenTag + "|" + CloseTag + "|" + HtmlComment + "|" + ProcessingInstruction + "|" + Declaration + "|" + Cdata + ")", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"\G" + MdText.Entity)]
    private static partial Regex EntityHere();

    [GeneratedRegex(@"\G[^\n`\[\]\\!<&*_]+")]
    private static partial Regex MainText();

    [GeneratedRegex(@"\G[ \t]*(?:\n[ \t]*)?")]
    private static partial Regex SpacesAndNewline();

    [GeneratedRegex(@"^[ \t\n\x0b\x0c\x0d]")]
    private static partial Regex WhitespaceChar();

    [GeneratedRegex(@"\G(?:""(?:\\" + MdText.Escapable + @"|\\[^\\]|[^\\""\x00])*""|'(?:\\" + MdText.Escapable + @"|\\[^\\]|[^\\'\x00])*'|\((?:\\" + MdText.Escapable + @"|\\[^\\]|[^\\()\x00])*\))")]
    private static partial Regex LinkTitle();

    [GeneratedRegex(@"\G<(?:[^<>\n\\\x00]|\\.)*>")]
    private static partial Regex LinkDestinationBraces();

    [GeneratedRegex(@"\G\[(?:[^\\\[\]]|\\.){0,1000}\]", RegexOptions.Singleline)]
    private static partial Regex LinkLabel();

    [GeneratedRegex(@"\G[ \t]*(?:\n|$)")]
    private static partial Regex SpaceAtEndOfLine();
}

/// <summary>
/// Bracketed text that looked like a link reference (<c>[note]</c>, <c>[text][label]</c>, <c>[text][]</c>) without a
/// definition; CommonMark prints it as text. <see cref="Line"/> is the body line of its opening bracket.
/// </summary>
internal sealed record MdUnresolvedReference(int Line, string Text, bool Image);
