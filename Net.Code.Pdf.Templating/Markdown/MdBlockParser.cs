using System.Globalization;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Markdown;

/// <summary>
/// Parses Markdown into a <see cref="MdNode"/> tree as CommonMark 0.31.2 specifies, plus GitHub pipe tables. Lines
/// are read one at a time into a tree of open blocks (the strategy of the specification's appendix); when all lines
/// are read, the inline content of paragraphs, headings and table cells is parsed with the link reference
/// definitions of the whole document.
/// </summary>
internal sealed partial class MdBlockParser
{
    private const int CodeIndent = 4;

    private const string PipeTableBodyMessage =
        "A ':::table' holds one pipe table: a header row, a delimiter row such as '|---|---|', then the rows.";

    private readonly MdNode _document = new(MdKind.Document, 1);
    private readonly Dictionary<string, (string Destination, string Title, string RawTitle)> _references;
    private MdNode _tip;
    private MdNode _oldTip;
    private MdNode _lastMatchedContainer;
    private string _line = string.Empty;
    private int _lineNumber;
    private int _offset;
    private int _column;
    private int _nextNonspace;
    private int _nextNonspaceColumn;
    private int _indent;
    private bool _indented;
    private bool _blank;
    private bool _partiallyConsumedTab;
    private bool _allClosed;

    private MdBlockParser(Dictionary<string, (string Destination, string Title, string RawTitle)>? references = null)
    {
        _references = references ?? new(StringComparer.Ordinal);
        _tip = _document;
        _oldTip = _document;
        _lastMatchedContainer = _document;
    }

    /// <summary>
    /// Parses <paramref name="markdown"/>; with <paramref name="unresolvedReferences"/>, collects the bracketed text
    /// that looked like a link reference but has no definition.
    /// </summary>
    public static MdNode Parse(
        string markdown,
        List<MdUnresolvedReference>? unresolvedReferences = null,
        IReadOnlySet<string>? footnotes = null)
    {
        var parser = new MdBlockParser();
        var text = markdown.Replace('\0', '�');
        var lines = LineEnding().Split(text);
        var count = lines.Length;
        if (text.Length > 0 && text[^1] == '\n')
        {
            count--;
        }

        for (var i = 0; i < count; i++)
        {
            parser.IncorporateLine(lines[i]);
        }

        for (var open = parser._document.LastChild; open is { Open: true }; open = open.LastChild)
        {
            if (open.Kind is MdKind.Directive or MdKind.DirectiveBlock)
            {
                throw new MdSyntaxException(open.StartLine, $"Directive '{open.DirectiveName}' is missing a closing ':::' line.");
            }
        }

        while (parser._tip != parser._document)
        {
            parser.Finalize(parser._tip, count);
        }

        parser.Finalize(parser._document, count);
        MdInlineParser.ParseAll(parser._document, parser._references, unresolvedReferences, footnotes);
        return parser._document;
    }

    // A :::paragraph or :::heading body, or a :::image caption, is inline Markdown: one paragraph of its lines (whatever they look like), parsed with the
    // other paragraphs, so link references apply. Leading blank lines and indentation don't count, as in a paragraph.
    private static void AddDirectiveParagraph(MdNode directive)
    {
        if (!string.Equals(directive.DirectiveName, "paragraph", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(directive.DirectiveName, "image", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(directive.DirectiveName, "heading", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var lines = directive.Literal!.Split('\n');
        var first = 0;
        while (first < lines.Length && string.IsNullOrWhiteSpace(lines[first]))
        {
            first++;
        }

        if (first == lines.Length)
        {
            return;
        }

        var paragraph = new MdNode(MdKind.Paragraph, directive.StartLine + 1 + first);
        paragraph.Content.Append(string.Join('\n', lines[first..].Select(line => line.TrimStart(' ', '\t'))));
        directive.AppendChild(paragraph);
    }

    // A :::table body is one pipe table, parsed as blocks with the document's link references. A YAML body (the
    // earlier table syntax, 'columns:' and 'cells:') fails naming what to write instead.
    private void AddDirectiveTable(MdNode directive)
    {
        if (!string.Equals(directive.DirectiveName, "table", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var lines = directive.Literal!.Split('\n');
        var first = lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.TrimStart(' ', '\t');
        if (first is not null &&
            (first.StartsWith("columns:", StringComparison.Ordinal) || first.StartsWith("cells:", StringComparison.Ordinal)))
        {
            throw new MdSyntaxException(
                directive.StartLine + 1 + Array.FindIndex(lines, line => !string.IsNullOrWhiteSpace(line)),
                "A ':::table' body is a pipe table, not 'columns:' and 'cells:': write a header row, a delimiter row such " +
                "as '|---|---:|' (its colons set the alignment), then the row, and set the widths with widths=\"...\".");
        }

        // No directive inside: each would be parsed again in its own nested parser (a stack overflow when deep).
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].AsSpan().TrimStart(" \t").StartsWith(":::"))
            {
                throw new MdSyntaxException(directive.StartLine + 1 + i, PipeTableBodyMessage);
            }
        }

        var parser = new MdBlockParser(_references) { _lineNumber = directive.StartLine };
        foreach (var line in lines)
        {
            parser.IncorporateLine(line);
        }

        while (parser._tip != parser._document)
        {
            parser.Finalize(parser._tip, parser._lineNumber);
        }

        if (parser._document.Children.ToList() is not [{ Kind: MdKind.Table } table])
        {
            throw new MdSyntaxException(directive.StartLine, PipeTableBodyMessage);
        }

        table.Unlink();
        directive.AppendChild(table);
    }

    private void IncorporateLine(string line)
    {
        var allMatched = true;
        var container = _document;
        _oldTip = _tip;
        _offset = 0;
        _column = 0;
        _blank = false;
        _partiallyConsumedTab = false;
        _lineNumber++;
        _line = line;

        // For each open block, check whether the line continues it.
        while (container.LastChild is { Open: true } lastChild)
        {
            container = lastChild;
            FindNextNonspace();
            switch (Continue(container))
            {
                case 0:
                    break;
                case 1:
                    allMatched = false;
                    break;
                default:
                    // A closing code fence: the line is done.
                    return;
            }

            if (!allMatched)
            {
                container = container.Parent!;
                break;
            }
        }

        _allClosed = container == _oldTip;
        _lastMatchedContainer = container;

        // A delimiter row under the last line of a paragraph turns that line into a table header.
        if (container.Kind == MdKind.Paragraph && container == _tip && TryStartTable(container))
        {
            return;
        }

        var matchedLeaf = container.Kind is not (MdKind.Paragraph or MdKind.Table) && AcceptsLines(container.Kind);

        // Look for new block starts.
        while (!matchedLeaf)
        {
            FindNextNonspace();
            if (!_indented && !MaybeSpecial(_line, _nextNonspace))
            {
                AdvanceNextNonspace();
                break;
            }

            var result = TryBlockStarts(container);
            if (result == 0)
            {
                AdvanceNextNonspace();
                break;
            }

            container = _tip;
            if (result == 2)
            {
                matchedLeaf = true;
            }
        }

        // What remains is text: a lazy paragraph continuation, or a line of the container.
        if (!_allClosed && !_blank && _tip.Kind == MdKind.Paragraph)
        {
            AddLine();
        }
        else
        {
            CloseUnmatchedBlocks();
            if (container.Kind == MdKind.Table)
            {
                if (!_blank)
                {
                    AddTableRow(container, _line[_offset..]);
                }
            }
            else if (AcceptsLines(container.Kind))
            {
                AddLine();
                if (container.Kind == MdKind.HtmlBlock && container.HtmlBlockType is >= 1 and <= 5
                    && HtmlBlockClose(container.HtmlBlockType).IsMatch(_line[_offset..]))
                {
                    Finalize(container, _lineNumber);
                }
            }
            else if (_offset < line.Length && !_blank)
            {
                AddChild(MdKind.Paragraph);
                AdvanceNextNonspace();
                AddLine();
            }
        }

    }

    // 0: matched, 1: not matched, 2: the line is done (a closing fence).
    private int Continue(MdNode container)
    {
        switch (container.Kind)
        {
            case MdKind.Document:
            case MdKind.List:
                return 0;
            case MdKind.BlockQuote:
                if (!_indented && Peek(_nextNonspace) == '>')
                {
                    AdvanceNextNonspace();
                    AdvanceOffset(1, columns: false);
                    if (MdText.IsSpaceOrTab(Peek(_offset)))
                    {
                        AdvanceOffset(1, columns: true);
                    }

                    return 0;
                }

                return 1;
            case MdKind.Item:
                if (_blank)
                {
                    if (container.FirstChild is null)
                    {
                        // A blank line after an empty item ends it.
                        return 1;
                    }

                    AdvanceNextNonspace();
                    return 0;
                }

                var data = container.ListData!;
                if (_indent >= data.MarkerOffset + data.Padding)
                {
                    AdvanceOffset(data.MarkerOffset + data.Padding, columns: true);
                    return 0;
                }

                return 1;
            case MdKind.Heading:
            case MdKind.ThematicBreak:
                return 1;
            case MdKind.CodeBlock:
                if (container.IsFenced)
                {
                    var closing = _indent <= 3 && Peek(_nextNonspace) == container.FenceChar
                        ? ClosingCodeFence().Match(_line, _nextNonspace)
                        : null;
                    if (closing is { Success: true } && closing.Length >= container.FenceLength)
                    {
                        Finalize(container, _lineNumber);
                        return 2;
                    }

                    // Skip the fence's own indentation.
                    for (var i = container.FenceOffset; i > 0 && MdText.IsSpaceOrTab(Peek(_offset)); i--)
                    {
                        AdvanceOffset(1, columns: true);
                    }

                    return 0;
                }

                if (_indent >= CodeIndent)
                {
                    AdvanceOffset(CodeIndent, columns: true);
                    return 0;
                }

                if (_blank)
                {
                    AdvanceNextNonspace();
                    return 0;
                }

                return 1;
            case MdKind.HtmlBlock:
                return _blank && container.HtmlBlockType is 6 or 7 ? 1 : 0;
            case MdKind.Directive:
                if (IsDirectiveClose())
                {
                    Finalize(container, _lineNumber);
                    return 2;
                }

                return 0;
            case MdKind.DirectiveBlock:
                if (!_indented && IsDirectiveClose() && ClosesDirectiveBlock(container))
                {
                    while (_tip != container)
                    {
                        Finalize(_tip, _lineNumber - 1);
                    }

                    Finalize(container, _lineNumber);
                    return 2;
                }

                return 0;
            case MdKind.Paragraph:
            case MdKind.Table:
                return _blank ? 1 : 0;
            default:
                return 1;
        }
    }

    private bool IsDirectiveClose() => _line.AsSpan().Trim(" \t").SequenceEqual(":::");

    // A ':::' line closes the innermost open directive, unless it is the content of an open code or HTML block.
    private static bool ClosesDirectiveBlock(MdNode container)
    {
        for (var open = container.LastChild; open is { Open: true }; open = open.LastChild)
        {
            if (open.Kind is MdKind.DirectiveBlock or MdKind.Directive || (open.Kind == MdKind.CodeBlock && open.IsFenced) || open.Kind == MdKind.HtmlBlock)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AcceptsLines(MdKind kind) =>
        kind is MdKind.Paragraph or MdKind.CodeBlock or MdKind.HtmlBlock or MdKind.Table or MdKind.Directive;

    private static bool CanContain(MdKind parent, MdKind child) => parent switch
    {
        MdKind.Document or MdKind.BlockQuote or MdKind.Item or MdKind.DirectiveBlock => child != MdKind.Item,
        MdKind.List => child == MdKind.Item,
        _ => false,
    };

    // 0: no block start, 1: a container started, 2: a leaf started (the rest of the line is its content).
    private int TryBlockStarts(MdNode container)
    {
        var rest = _line.AsSpan(_nextNonspace);

        // Directive: only at the top level and in a :::if; it interrupts a paragraph.
        if (!_indented && rest.StartsWith(":::"))
        {
            StartDirective(container, rest[3..].Trim(" \t").ToString());
            return 2;
        }

        // Block quote.
        if (!_indented && Peek(_nextNonspace) == '>')
        {
            AdvanceNextNonspace();
            AdvanceOffset(1, columns: false);
            if (MdText.IsSpaceOrTab(Peek(_offset)))
            {
                AdvanceOffset(1, columns: true);
            }

            CloseUnmatchedBlocks();
            CheckNesting(AddChild(MdKind.BlockQuote));
            return 1;
        }

        // ATX heading.
        if (!_indented && AtxHeadingMarker().Match(_line, _nextNonspace) is { Success: true } atx)
        {
            AdvanceNextNonspace();
            AdvanceOffset(atx.Length, columns: false);
            CloseUnmatchedBlocks();
            var heading = AddChild(MdKind.Heading);
            heading.Level = atx.Value.Trim().Length;
            var content = AtxEmptyClosing().Replace(_line[_offset..], string.Empty);
            heading.Content.Append(AtxClosing().Replace(content, string.Empty));
            AdvanceOffset(_line.Length - _offset, columns: false);
            return 2;
        }

        // Fenced code block.
        if (!_indented && CodeFence().Match(_line, _nextNonspace) is { Success: true } fence)
        {
            CloseUnmatchedBlocks();
            var code = AddChild(MdKind.CodeBlock);
            code.IsFenced = true;
            code.FenceLength = fence.Length;
            code.FenceChar = fence.Value[0];
            code.FenceOffset = _indent;
            AdvanceNextNonspace();
            AdvanceOffset(fence.Length, columns: false);
            return 2;
        }

        // HTML block.
        if (!_indented && Peek(_nextNonspace) == '<')
        {
            var text = _line[_nextNonspace..];
            for (var type = 1; type <= 7; type++)
            {
                if (HtmlBlockOpen(type).IsMatch(text)
                    && (type < 7 || (container.Kind != MdKind.Paragraph && !(!_allClosed && !_blank && _tip.Kind == MdKind.Paragraph))))
                {
                    CloseUnmatchedBlocks();
                    var html = AddChild(MdKind.HtmlBlock);
                    html.HtmlBlockType = type;
                    return 2;
                }
            }
        }

        // Setext heading underline.
        if (!_indented && container.Kind == MdKind.Paragraph && SetextHeadingLine().IsMatch(rest))
        {
            CloseUnmatchedBlocks();
            var content = RemoveReferenceDefinitions(container.Content.ToString());
            if (content.Length > 0)
            {
                var heading = new MdNode(MdKind.Heading, container.StartLine)
                {
                    Level = rest[0] == '=' ? 1 : 2,
                    SetextLine = _lineNumber,
                };
                heading.Content.Append(content);
                container.InsertAfter(heading);
                container.Unlink();
                _tip = heading;
                AdvanceOffset(_line.Length - _offset, columns: false);
                return 2;
            }

            container.Content.Clear();
            container.Content.Append(content);
        }

        // Thematic break.
        if (!_indented && ThematicBreak().IsMatch(rest))
        {
            CloseUnmatchedBlocks();
            AddChild(MdKind.ThematicBreak);
            AdvanceOffset(_line.Length - _offset, columns: false);
            return 2;
        }

        // List item.
        if ((!_indented || container.Kind == MdKind.List) && ParseListMarker(container) is { } data)
        {
            CloseUnmatchedBlocks();
            if (_tip.Kind != MdKind.List || !_tip.ListData!.Matches(data))
            {
                var list = AddChild(MdKind.List);
                list.ListData = new MdListData
                {
                    Ordered = data.Ordered,
                    BulletChar = data.BulletChar,
                    Start = data.Start,
                    Delimiter = data.Delimiter,
                    MarkerOffset = data.MarkerOffset,
                    Padding = data.Padding,
                };
            }

            var item = AddChild(MdKind.Item);
            item.ListData = data;
            CheckNesting(item);
            return 1;
        }

        // Indented code block.
        if (_indented && _tip.Kind != MdKind.Paragraph && !_blank)
        {
            AdvanceOffset(CodeIndent, columns: true);
            CloseUnmatchedBlocks();
            AddChild(MdKind.CodeBlock);
            return 2;
        }

        return 0;
    }

    // Fail at the first container too deep, before opening thousands of them (each line walks the open blocks).
    private void CheckNesting(MdNode block)
    {
        var depth = 0;
        for (var node = block; node is not null; node = node.Parent)
        {
            if (node.Kind is MdKind.BlockQuote or MdKind.List or MdKind.DirectiveBlock &&
                ++depth > MarkdownTemplateParser.MaxNestingDepth)
            {
                throw new MdSyntaxException(_lineNumber, $"Blocks are nested more than {MarkdownTemplateParser.MaxNestingDepth} levels deep.");
            }
        }
    }

    private void StartDirective(MdNode container, string payload)
    {
        var host = container;
        while (host.Kind is MdKind.Paragraph or MdKind.Table or MdKind.List)
        {
            host = host.Parent!;
        }

        if (host.Kind is not (MdKind.Document or MdKind.DirectiveBlock))
        {
            throw new MdSyntaxException(_lineNumber, "Directives can't be nested in lists or quotes.");
        }

        if (payload.Length == 0)
        {
            throw new MdSyntaxException(_lineNumber, "Unexpected directive closing line ':::'.");
        }

        var separator = payload.AsSpan().IndexOfAny(' ', '\t');
        var name = (separator < 0 ? payload : payload[..separator]).ToLowerInvariant();
        if (name == "divider")
        {
            throw new MdSyntaxException(_lineNumber, "Directive ':::divider' doesn't exist: write a thematic break ('---', after a blank line) instead.");
        }

        // Fail at the first block too deep, before opening thousands of them (each line walks the open blocks).
        if (MarkdownTemplateParser.HoldsBlocks(name))
        {
            var depth = 0;
            for (var open = host; open.Kind == MdKind.DirectiveBlock; open = open.Parent!)
            {
                if (++depth >= MarkdownTemplateParser.MaxNestingDepth)
                {
                    throw new MdSyntaxException(_lineNumber, $"Blocks are nested more than {MarkdownTemplateParser.MaxNestingDepth} levels deep.");
                }
            }
        }

        CloseUnmatchedBlocks();
        var directive = AddChild(MarkdownTemplateParser.HoldsBlocks(name) ? MdKind.DirectiveBlock : MdKind.Directive);
        directive.DirectiveName = name;
        directive.Info = separator < 0 ? string.Empty : payload[(separator + 1)..].Trim(' ', '\t');
        AdvanceOffset(_line.Length - _offset, columns: false);
    }

    private MdListData? ParseListMarker(MdNode container)
    {
        if (_indent >= 4)
        {
            return null;
        }

        var markerOffset = _indent;
        bool ordered;
        char bullet = '\0', delimiter = '\0';
        var start = 0;
        int markerLength;
        var c = Peek(_nextNonspace);
        if (c is '*' or '+' or '-')
        {
            ordered = false;
            bullet = c;
            markerLength = 1;
        }
        else if (OrderedListMarker().Match(_line, _nextNonspace) is { Success: true } match
                 && (container.Kind != MdKind.Paragraph || match.Groups[1].Value == "1"))
        {
            ordered = true;
            start = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            delimiter = match.Groups[2].Value[0];
            markerLength = match.Length;
        }
        else
        {
            return null;
        }

        // The marker must be followed by a space, a tab or the end of the line.
        var next = Peek(_nextNonspace + markerLength);
        if (!(next is '\0' or ' ' or '\t'))
        {
            return null;
        }

        // An item that interrupts a paragraph must not be empty.
        if (container.Kind == MdKind.Paragraph && MdText.IsBlank(_line[(_nextNonspace + markerLength)..]))
        {
            return null;
        }

        AdvanceNextNonspace();
        AdvanceOffset(markerLength, columns: true);
        var spacesStartColumn = _column;
        var spacesStartOffset = _offset;
        do
        {
            AdvanceOffset(1, columns: true);
            next = Peek(_offset);
        }
        while (_column - spacesStartColumn < 5 && MdText.IsSpaceOrTab(next));

        var blankItem = Peek(_offset) == '\0';
        var spacesAfterMarker = _column - spacesStartColumn;
        int padding;
        if (spacesAfterMarker >= 5 || spacesAfterMarker < 1 || blankItem)
        {
            padding = markerLength + 1;
            _column = spacesStartColumn;
            _offset = spacesStartOffset;
            if (MdText.IsSpaceOrTab(Peek(_offset)))
            {
                AdvanceOffset(1, columns: true);
            }
        }
        else
        {
            padding = markerLength + spacesAfterMarker;
        }

        return new MdListData
        {
            Ordered = ordered,
            BulletChar = bullet,
            Start = start,
            Delimiter = delimiter,
            MarkerOffset = markerOffset,
            Padding = padding,
        };
    }

    // GitHub pipe tables: the paragraph's last line is the header row and this line the delimiter row, with the same
    // number of cells; the delimiter row must contain a pipe (so "Title\n---" stays a setext heading).
    private bool TryStartTable(MdNode paragraph)
    {
        if (_indented || _blank)
        {
            return false;
        }

        var delimiterLine = _line[_nextNonspace..];
        if (!delimiterLine.Contains('|', StringComparison.Ordinal) || !DelimiterRow().IsMatch(delimiterLine))
        {
            return false;
        }

        var content = paragraph.Content.ToString();
        var withoutLastNewline = content.EndsWith('\n') ? content[..^1] : content;
        var lastLineStart = withoutLastNewline.LastIndexOf('\n') + 1;
        var headerLine = withoutLastNewline[lastLineStart..];
        var alignments = SplitRow(delimiterLine).Select(cell => Alignment(cell.Trim())).ToArray();
        var headerCells = SplitRow(headerLine);
        if (headerCells.Count != alignments.Length)
        {
            return false;
        }

        // Earlier lines stay a paragraph (if anything remains after its reference definitions).
        var headerLineNumber = _lineNumber - 1;
        var before = content[..lastLineStart];
        paragraph.Content.Clear();
        paragraph.Content.Append(before);
        var parent = paragraph.Parent!;
        Finalize(paragraph, headerLineNumber - 1);
        if (paragraph.Parent is not null && MdText.IsBlank(paragraph.Content.ToString()))
        {
            paragraph.Unlink();
        }

        _tip = parent;
        var table = AddChild(MdKind.Table);
        table.StartLine = headerLineNumber;
        table.Alignments = alignments;
        AddRow(table, headerCells, headerLineNumber);
        _offset = _line.Length;
        return true;
    }

    private void AddTableRow(MdNode table, string line) => AddRow(table, SplitRow(line.Trim(' ', '\t')), _lineNumber);

    private static void AddRow(MdNode table, List<string> cells, int lineNumber)
    {
        var row = new MdNode(MdKind.TableRow, lineNumber) { EndLine = lineNumber, Open = false };
        var columns = table.Alignments!.Length;
        for (var i = 0; i < columns; i++)
        {
            var cell = new MdNode(MdKind.TableCell, lineNumber) { EndLine = lineNumber, Open = false, Alignment = table.Alignments[i] };
            cell.Content.Append(i < cells.Count ? cells[i].Trim(' ', '\t').Replace("\\|", "|", StringComparison.Ordinal) : string.Empty);
            row.AppendChild(cell);
        }

        table.AppendChild(row);
        table.EndLine = lineNumber;
    }

    // Splits a row at pipes that aren't escaped, without the outer pipes.
    private static List<string> SplitRow(string line)
    {
        var text = line.Trim(' ', '\t');
        var cells = new List<string>();
        var start = 0;
        if (text.StartsWith('|'))
        {
            start = 1;
        }

        var cellStart = start;
        var endsWithPipe = false;
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length)
            {
                i++;
                continue;
            }

            if (text[i] == '|')
            {
                cells.Add(text[cellStart..i]);
                cellStart = i + 1;
                endsWithPipe = i == text.Length - 1;
            }
        }

        if (!endsWithPipe)
        {
            cells.Add(text[cellStart..]);
        }

        return cells;
    }

    private static MdAlignment Alignment(string cell) => (cell.StartsWith(':'), cell.EndsWith(':')) switch
    {
        (true, true) => MdAlignment.Center,
        (true, false) => MdAlignment.Left,
        (false, true) => MdAlignment.Right,
        _ => MdAlignment.None,
    };

    private string RemoveReferenceDefinitions(string content)
    {
        while (content.Length > 0 && content[0] == '['
               && MdInlineParser.ParseReference(content, _references) is var consumed and > 0)
        {
            content = content[consumed..];
        }

        return content;
    }

    private void Finalize(MdNode block, int lineNumber)
    {
        var above = block.Parent;
        block.Open = false;
        block.EndLine = lineNumber;
        switch (block.Kind)
        {
            case MdKind.Paragraph:
                {
                    var content = block.Content.ToString();
                    var remaining = RemoveReferenceDefinitions(content);
                    if (remaining.Length != content.Length)
                    {
                        block.Content.Clear();
                        block.Content.Append(remaining);
                        if (MdText.IsBlank(remaining))
                        {
                            block.Unlink();
                        }
                    }

                    break;
                }

            case MdKind.CodeBlock:
                FinalizeCode(block);
                break;
            case MdKind.HtmlBlock:
                {
                    var content = block.Content.ToString();
                    block.Literal = content.EndsWith('\n') ? content[..^1] : content;
                    break;
                }

            case MdKind.Directive:
                {
                    // The first line is what followed the opening line's attributes (nothing); the body is the rest.
                    var content = block.Content.ToString();
                    var newline = content.IndexOf('\n', StringComparison.Ordinal);
                    var body = newline < 0 ? string.Empty : content[(newline + 1)..];
                    block.Literal = body.EndsWith('\n') ? body[..^1] : body;
                    AddDirectiveParagraph(block);
                    AddDirectiveTable(block);
                    break;
                }

            case MdKind.Item:
                // An item ends with its last child (trailing blank lines don't count); an empty item on its marker line.
                block.EndLine = block.LastChild?.EndLine ?? block.StartLine;
                break;
            case MdKind.List:
                FinalizeList(block);
                break;
        }

        _tip = above ?? _document;
    }

    private static void FinalizeCode(MdNode block)
    {
        var content = block.Content.ToString();
        if (block.IsFenced)
        {
            var newline = content.IndexOf('\n', StringComparison.Ordinal);
            var firstLine = newline < 0 ? content : content[..newline];
            block.Info = MdText.Unescape(firstLine.Trim(' ', '\t', '\n'));
            block.Literal = newline < 0 ? string.Empty : content[(newline + 1)..];
            return;
        }

        var lines = content.Split('\n').ToList();
        while (lines.Count > 0 && MdText.IsBlank(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        block.Literal = string.Join('\n', lines) + "\n";
        block.EndLine = block.StartLine + lines.Count - 1;
    }

    // A list is loose when items, or blocks directly in an item, are separated by a blank line.
    private static void FinalizeList(MdNode list)
    {
        var data = list.ListData!;
        for (var item = list.FirstChild; item is not null; item = item.Next)
        {
            if (item.Next is not null && item.EndLine + 1 < item.Next.StartLine)
            {
                data.Tight = false;
                break;
            }

            for (var child = item.FirstChild; child is not null; child = child.Next)
            {
                if (child.Next is not null && child.EndLine + 1 < child.Next.StartLine)
                {
                    data.Tight = false;
                    break;
                }
            }

            if (!data.Tight)
            {
                break;
            }
        }

        list.EndLine = list.LastChild?.EndLine ?? list.StartLine;
    }

    private MdNode AddChild(MdKind kind)
    {
        while (!CanContain(_tip.Kind, kind))
        {
            Finalize(_tip, _lineNumber - 1);
        }

        var block = new MdNode(kind, _lineNumber);
        _tip.AppendChild(block);
        _tip = block;
        return block;
    }

    private void CloseUnmatchedBlocks()
    {
        if (_allClosed)
        {
            return;
        }

        while (_oldTip != _lastMatchedContainer)
        {
            var parent = _oldTip.Parent!;
            Finalize(_oldTip, _lineNumber - 1);
            _oldTip = parent;
        }

        _allClosed = true;
    }

    private void AddLine()
    {
        if (_partiallyConsumedTab)
        {
            // A tab only partly used as indentation: the rest of its width becomes spaces.
            _offset++;
            _tip.Content.Append(' ', 4 - (_column % 4));
        }

        _tip.Content.Append(_line, _offset, _line.Length - _offset).Append('\n');
    }

    private void FindNextNonspace()
    {
        var i = _offset;
        var columns = _column;
        var c = '\0';
        while (i < _line.Length)
        {
            c = _line[i];
            if (c == ' ')
            {
                i++;
                columns++;
            }
            else if (c == '\t')
            {
                i++;
                columns += 4 - (columns % 4);
            }
            else
            {
                break;
            }
        }

        _blank = i >= _line.Length;
        _nextNonspace = i;
        _nextNonspaceColumn = columns;
        _indent = _nextNonspaceColumn - _column;
        _indented = _indent >= CodeIndent;
    }

    private void AdvanceNextNonspace()
    {
        _offset = _nextNonspace;
        _column = _nextNonspaceColumn;
        _partiallyConsumedTab = false;
    }

    private void AdvanceOffset(int count, bool columns)
    {
        while (count > 0 && _offset < _line.Length)
        {
            if (_line[_offset] == '\t')
            {
                var charsToTab = 4 - (_column % 4);
                if (columns)
                {
                    _partiallyConsumedTab = charsToTab > count;
                    var charsToAdvance = Math.Min(charsToTab, count);
                    _column += charsToAdvance;
                    _offset += _partiallyConsumedTab ? 0 : 1;
                    count -= charsToAdvance;
                }
                else
                {
                    _partiallyConsumedTab = false;
                    _column += charsToTab;
                    _offset++;
                    count--;
                }
            }
            else
            {
                _partiallyConsumedTab = false;
                _offset++;
                _column++;
                count--;
            }
        }
    }

    private char Peek(int index) => index < _line.Length ? _line[index] : '\0';

    private static bool MaybeSpecial(string line, int index) =>
        index < line.Length && line[index] is ':' or '#' or '`' or '~' or '*' or '+' or '_' or '=' or '<' or '>' or '-' or (>= '0' and <= '9');

    private static Regex HtmlBlockOpen(int type) => type switch
    {
        1 => HtmlBlockOpen1(),
        2 => HtmlBlockOpen2(),
        3 => HtmlBlockOpen3(),
        4 => HtmlBlockOpen4(),
        5 => HtmlBlockOpen5(),
        6 => HtmlBlockOpen6(),
        _ => HtmlBlockOpen7(),
    };

    private static Regex HtmlBlockClose(int type) => type switch
    {
        1 => HtmlBlockClose1(),
        2 => HtmlBlockClose2(),
        3 => HtmlBlockClose3(),
        4 => HtmlBlockClose4(),
        _ => HtmlBlockClose5(),
    };

    [GeneratedRegex(@"\r\n|\n|\r")]
    private static partial Regex LineEnding();

    [GeneratedRegex(@"\G#{1,6}(?:[ \t]+|$)")]
    private static partial Regex AtxHeadingMarker();

    [GeneratedRegex(@"^[ \t]*#+[ \t]*$")]
    private static partial Regex AtxEmptyClosing();

    [GeneratedRegex(@"[ \t]+#+[ \t]*$")]
    private static partial Regex AtxClosing();

    [GeneratedRegex(@"\G(?:`{3,}(?!.*`)|~{3,})")]
    private static partial Regex CodeFence();

    [GeneratedRegex(@"\G(?:`{3,}|~{3,})(?=[ \t]*$)")]
    private static partial Regex ClosingCodeFence();

    [GeneratedRegex(@"^(?:=+|-+)[ \t]*$")]
    private static partial Regex SetextHeadingLine();

    [GeneratedRegex(@"^(?:(?:\*[ \t]*){3,}|(?:_[ \t]*){3,}|(?:-[ \t]*){3,})$")]
    private static partial Regex ThematicBreak();

    [GeneratedRegex(@"\G([0-9]{1,9})([.)])")]
    private static partial Regex OrderedListMarker();

    [GeneratedRegex(@"^\|?[ \t]*:?-+:?[ \t]*(?:\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$")]
    private static partial Regex DelimiterRow();

    [GeneratedRegex(@"^<(?:script|pre|textarea|style)(?:[ \t]|>|$)", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBlockOpen1();

    [GeneratedRegex("^<!--")]
    private static partial Regex HtmlBlockOpen2();

    [GeneratedRegex(@"^<\?")]
    private static partial Regex HtmlBlockOpen3();

    [GeneratedRegex("^<![A-Za-z]")]
    private static partial Regex HtmlBlockOpen4();

    [GeneratedRegex(@"^<!\[CDATA\[")]
    private static partial Regex HtmlBlockOpen5();

    [GeneratedRegex(@"^</?(?:address|article|aside|base|basefont|blockquote|body|caption|center|col|colgroup|dd|details|dialog|dir|div|dl|dt|fieldset|figcaption|figure|footer|form|frame|frameset|h[123456]|head|header|hr|html|iframe|legend|li|link|main|menu|menuitem|nav|noframes|ol|optgroup|option|p|param|search|section|summary|table|tbody|td|tfoot|th|thead|title|tr|track|ul)(?:[ \t]|/?>|$)", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBlockOpen6();

    [GeneratedRegex("^(?:" + MdInlineParser.OpenTag + "|" + MdInlineParser.CloseTag + @")[ \t]*$", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBlockOpen7();

    [GeneratedRegex("</(?:script|pre|textarea|style)>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBlockClose1();

    [GeneratedRegex("-->")]
    private static partial Regex HtmlBlockClose2();

    [GeneratedRegex(@"\?>")]
    private static partial Regex HtmlBlockClose3();

    [GeneratedRegex(">")]
    private static partial Regex HtmlBlockClose4();

    [GeneratedRegex(@"\]\]>")]
    private static partial Regex HtmlBlockClose5();
}
