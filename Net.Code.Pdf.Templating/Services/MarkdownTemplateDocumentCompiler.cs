using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Checks;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Binds a parsed Markdown template to JSON records. Everything that doesn't depend on a record (directives,
/// attributes, conditions, placeholder filters) is checked once in the constructor; afterwards the compiler is
/// immutable, so one instance binds records on any number of threads.
/// </summary>
internal sealed partial class MarkdownTemplateDocumentCompiler
{
    private static readonly string[] TableBorderValues = MarkdownTemplateParser.TableBorderValues;

    /// <summary>The longest link destination, so its percent-encoded form fits in a PDF string.</summary>
    internal const int MaxLinkLength = 8000;

    private readonly MarkdownTemplateDefinition _definition;
    private readonly string? _templateName;
    private readonly bool _asciiSpaces;

    // Filled in the constructor and only read afterwards.
    private readonly Dictionary<string, PlaceholderFilter> _filters = new(StringComparer.Ordinal);

    public MarkdownTemplateDocumentCompiler(string templateContent, string? templateName, IAssetProvider? assets = null)
    {
        _definition = MarkdownTemplateParser.Parse(templateContent, templateName, assets);
        _templateName = templateName;

        // Formatted values use plain spaces with the standard fonts, as they always have (no-break spaces would
        // extract differently).
        _asciiSpaces = FontRegistry.TryResolve(_definition.Theme?.FontName, _definition.Fonts, out var family) &&
            family.IsStandard;

        if (!string.IsNullOrWhiteSpace(_definition.DocumentTitleTemplate))
        {
            ValidatePlaceholders(_definition.DocumentTitleTemplate, _definition.DocumentTitleLine);
        }

        ValidateStaticNodes(_definition.Nodes);
        ValidateFootnotes();

        // With a data declaration, every path the template uses must name a declared field of a suitable type;
        // without one, the shape is inferred from those paths.
        var uses = DataUses();
        Uses = uses;
        if (_definition.Data is { } data && DataShapeChecker.Check(data, uses) is { } problem)
        {
            throw CreateBindingException(problem.Line, problem.Message);
        }

        DataShape = _definition.Data ?? DataShapeInference.Infer(uses);

        // A check may only name declared fields; allFieldsShown is the same for every record, so it is found here once.
        if (_definition.Data is { } declared && CheckShape.Check(declared, _definition.Checks) is { } checkProblem)
        {
            throw MarkdownTemplateParser.CreateParseException(templateName, checkProblem.Line, checkProblem.Message);
        }

        UnusedFields = _definition.Checks.Any(check => check is AllFieldsShownCheck)
            ? CheckShape.UnusedFields(DataShape, uses)
            : [];
    }

    // Only a page note can refer to a note, and only to an endnote.
    private void ValidateFootnotes()
    {
        var marked = _definition.Page?.Footnotes == DocumentFootnotes.Marked;
        foreach (var note in _definition.Footnotes)
        {
            var references = note.Spans.Where(span => span.Kind == TemplateSpanKind.FootnoteReference);
            if (references.Any(reference => !marked || !BookBlocks.IsMarked(note.Label) || BookBlocks.IsMarked(reference.Text)))
            {
                throw CreateBindingException(
                    note.LineNumber,
                    "A footnote can't refer to another footnote, except with page.footnotes: marked: there a note whose label starts with '*' can refer to one whose label doesn't.");
            }
        }
    }

    /// <summary>Every data path the template uses, in template order (<see cref="DataUses"/>).</summary>
    public IReadOnlyList<DataUse> Uses { get; }

    /// <summary>The fields of the data shape the template never uses (for <c>allFieldsShown</c>), with their line.</summary>
    public IReadOnlyList<(string Path, int Line)> UnusedFields { get; }

    /// <summary>
    /// A check's <c>when:</c> on the record, as <c>:::if</c> would evaluate it; a field the record doesn't have is null.
    /// </summary>
    public bool IsConditionTrue(JsonElement record, ConditionExpression condition)
    {
        var context = new BindingContext(record, null, default, CultureInfo.InvariantCulture);
        return condition.Evaluate(TryResolvePath(condition.Path, context, out var resolved) ? resolved : null);
    }

    /// <summary>The number of items of a check's <c>when: { count: array }</c>; 0 when the record has none (or null).</summary>
    public int CountItems(JsonElement record, string path, RecordReference recordReference, int line)
    {
        var context = new BindingContext(record, null, recordReference, CultureInfo.InvariantCulture);
        if (!TryResolvePath(path, context, out var resolved) || resolved.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return 0;
        }

        return resolved.ValueKind == JsonValueKind.Array
            ? resolved.GetArrayLength()
            : throw CreateBindingException(line, recordReference, $"when's count '{path}' must be an array, not {resolved.ValueKind}.");
    }

    /// <summary>The shape of a record: the template's <c>data:</c> declaration, or else inferred from the template.</summary>
    public DataShape DataShape { get; }

    /// <summary>Whether the template has code spans, which are set in the code font.</summary>
    public bool UsesCodeFont => HasCode(_definition.Nodes);

    /// <summary>The parsed template (front matter and nodes), shared by every record.</summary>
    public MarkdownTemplateDefinition Definition => _definition;

    /// <summary>
    /// Binds one record: the document specification plus, for every block, the template line it comes from.
    /// </summary>
    public BoundDocument Bind(JsonElement record, RecordReference recordReference, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        var context = new BindingContext(record, null, recordReference, culture);
        var blocks = new List<DocumentBlockSpec>();
        var blockLines = new List<int>();

        BindNodes(_definition.Nodes, context, blocks, blockLines, containers: null);
        for (var index = 0; index < blocks.Count; index++)
        {
            blocks[index].Line = blockLines[index];
        }

        var noteIds = BookBlocks.ResolveFootnotes(blocks, _definition.Footnotes, note => BindSpans(note.Spans, context), _definition.Page?.Footnotes ?? DocumentFootnotes.End);
        HeadingAnchors.Resolve(blocks, (line, message) => CreateBindingException(line, recordReference, message), noteIds);
        BookBlocks.FillTablesOfContents(blocks);
        blockLines = blocks.Select(block => block.Line).ToList();

        var documentTitle = string.IsNullOrWhiteSpace(_definition.DocumentTitleTemplate)
            ? null
            : Interpolate(_definition.DocumentTitleTemplate!, context, _definition.DocumentTitleLine);

        var spec = new DocumentTemplateSpec
        {
            DocumentTitle = documentTitle,
            Culture = culture,
            // Page, theme and font specs are immutable (init-only), so every record can share them.
            Page = _definition.Page,
            Theme = _definition.Theme,
            Fonts = _definition.Fonts,
            Styles = _definition.Styles,
            Blocks = blocks,
            OutlineLevels = _definition.OutlineLevels,
        };

        return new BoundDocument(spec, blockLines);
    }

    /// <summary>
    /// Every block the template can produce, built from its attributes without data (text and image paths are left
    /// out), with a label (<c>paragraph</c>, <c>table</c>, ...) and its line: for checks that don't depend on a record.
    /// </summary>
    public IReadOnlyList<TemplateBlock> TemplateBlocks()
    {
        var blocks = new List<TemplateBlock>();
        CollectTemplateBlocks(_definition.Nodes, blocks);
        return blocks;
    }

    private void CollectTemplateBlocks(IReadOnlyList<MarkdownTemplateNode> nodes, List<TemplateBlock> blocks)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case MarkdownHeadingNode headingNode:
                    blocks.Add(new TemplateBlock(
                        new DocumentBlockSpec { Type = DocumentBlockTypes.Heading, Level = headingNode.Level, Look = headingNode.Look },
                        "heading",
                        headingNode.LineNumber,
                        []));
                    break;
                case MarkdownDirectiveNode directiveNode:
                    blocks.Add(new TemplateBlock(
                        BuildTemplateBlock(directiveNode),
                        directiveNode.Name.ToLowerInvariant(),
                        directiveNode.LineNumber,
                        []));
                    break;
                case MarkdownIfNode ifNode:
                    CollectTemplateBlocks(ifNode.Children, blocks);
                    break;
                case MarkdownEachNode eachNode:
                    CollectTemplateBlocks(eachNode.Children, blocks);
                    break;
                case MarkdownWrapperNode groupNode:
                    CollectTemplateBlocks(groupNode.Children, blocks);
                    break;
                case MarkdownImageNode imageNode:
                    blocks.Add(new TemplateBlock(new DocumentBlockSpec { Type = DocumentBlockTypes.Image }, "image", imageNode.LineNumber, []));
                    break;
                case MarkdownTableNode tableNode:
                    blocks.Add(new TemplateBlock(
                        new DocumentBlockSpec
                        {
                            Type = DocumentBlockTypes.Table,
                            Columns = tableNode.Columns.Select(column => new DocumentTableColumnSpec { Align = column.Align }).ToList()
                        },
                        "table",
                        tableNode.LineNumber,
                        []));
                    break;
                case MarkdownQuoteNode quoteNode:
                    CollectTemplateBlocks(quoteNode.Children, blocks);
                    break;
                case MarkdownListNode listNode:
                    foreach (var item in listNode.Items)
                    {
                        CollectTemplateBlocks(item.Children, blocks);
                    }

                    break;
            }
        }
    }

    // The directive's attributes as a block, without binding; the default paragraph alignment is checked on its own.
    private DocumentBlockSpec BuildTemplateBlock(MarkdownDirectiveNode node)
    {
        if (node.Name.Equals("paragraph", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseParagraphDirectiveOptions(node);
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Paragraph,
                LeftCm = options.LeftCm,
                TopCm = options.TopCm,
                WidthCm = options.WidthCm,
                HeightCm = options.HeightCm,
                PaddingCm = options.PaddingCm,
                Look = options.Look,
                Alignment = options.Look?.Alignment
            };
        }

        if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseImageDirectiveOptions(node);
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Image,
                LeftCm = options.LeftCm,
                TopCm = options.TopCm,
                WidthCm = options.WidthCm,
                HeightCm = options.HeightCm,
                Look = options.Look,
                Alignment = options.Look?.Alignment
            };
        }

        if (node.Name.Equals("divider", StringComparison.OrdinalIgnoreCase))
        {
            return DividerBlock(node);
        }

        if (node.Name.Equals("spacer", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Spacer,
                SpacingCm = ParseSpacerDirectiveOptions(node).SpacingCm
            };
        }

        if (node.Name.Equals("table", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseTableDirectiveOptions(node);
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Table,
                Columns = node.Table!.Columns
                    .Select((column, index) => new DocumentTableColumnSpec { Align = column.Align, WidthCm = WidthOf(options, index) })
                    .ToList(),
                Borders = options.Borders
            };
        }

        if (node.Name.Equals("toc", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec { Type = DocumentBlockTypes.Toc, Level = ParseTocLevels(node), TocEntries = [] };
        }

        if (node.Name.Equals("footnotes", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec { Type = DocumentBlockTypes.Footnotes };
        }

        if (node.Name.Equals("page", StringComparison.OrdinalIgnoreCase))
        {
            return PageBlock(node);
        }

        return new DocumentBlockSpec { Type = DocumentBlockTypes.PageBreak, Side = ParsePageSide(node) };
    }

    // A :::page directive: the bands its page leaves out.
    private DocumentBlockSpec PageBlock(MarkdownDirectiveNode node) => new()
    {
        Type = DocumentBlockTypes.Page,
        ShowHeader = ParseNullableBooleanAttribute(node, "header"),
        ShowFooter = ParseNullableBooleanAttribute(node, "footer"),
        ShowPageNumber = ParseNullableBooleanAttribute(node, "pageNumber"),
    };

    // side= on :::pageBreak: right or left, in any case; null without it.
    private string? ParsePageSide(MarkdownDirectiveNode node)
    {
        if (!TryGetAttribute(node.Attributes, out var value, "side"))
        {
            return null;
        }

        return MarkdownTemplateParser.PageSides.FirstOrDefault(side => side.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw CreateBindingException(
                node.LineNumber,
                $"Directive 'pageBreak' attribute 'side' takes {string.Join(" or ", MarkdownTemplateParser.PageSides)}, not '{value}'.");
    }

    private static bool IsCode(TemplateSpan span) => span.Style.HasFlag(TemplateSpanStyle.Code);

    private static bool HasCode(IReadOnlyList<MarkdownTemplateNode> nodes) => nodes.Any(node => node switch
    {
        MarkdownParagraphNode paragraph => paragraph.Spans.Any(span => span.Style.HasFlag(TemplateSpanStyle.Code)),
        MarkdownImageNode image => image.Caption.Any(IsCode),
        MarkdownHeadingNode heading => heading.Spans.Any(span => span.Style.HasFlag(TemplateSpanStyle.Code)),
        MarkdownDirectiveNode { Spans: { } spans } => spans.Any(span => span.Style.HasFlag(TemplateSpanStyle.Code)),
        MarkdownDirectiveNode { Table: { } table } => HasCode([table]),
        MarkdownIfNode ifNode => HasCode(ifNode.Children),
        MarkdownEachNode eachNode => HasCode(eachNode.Children),
        MarkdownWrapperNode groupNode => HasCode(groupNode.Children),
        MarkdownCodeNode => true,
        MarkdownTableNode table => table.Columns.Any(column => column.Header.Any(IsCode)) ||
            table.Rows.Any(row => row.Cells.Any(cell => cell.Any(IsCode))),
        MarkdownQuoteNode quoteNode => HasCode(quoteNode.Children),
        MarkdownListNode listNode => listNode.Items.Any(item => HasCode(item.Children)),
        _ => false
    });

    private void ValidateStaticNodes(IReadOnlyList<MarkdownTemplateNode> nodes)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case MarkdownParagraphNode paragraphNode:
                    ValidateSpanPlaceholders(paragraphNode.Spans);
                    break;
                case MarkdownHeadingNode headingNode:
                    ValidateSpanPlaceholders(headingNode.Spans);
                    break;
                case MarkdownDirectiveNode directiveNode:
                    ValidateDirectiveConfiguration(directiveNode);
                    ValidateDirectivePlaceholders(directiveNode);
                    break;
                case MarkdownIfNode ifNode:
                    ValidateConditionExpression(ifNode.Condition, ifNode.LineNumber);
                    ValidateStaticNodes(ifNode.Children);
                    break;
                case MarkdownEachNode eachNode:
                    ValidateStaticNodes(eachNode.Children);
                    break;
                case MarkdownWrapperNode groupNode:
                    ValidateStaticNodes(groupNode.Children);
                    break;
                case MarkdownCodeNode codeNode:
                    ValidateSpanPlaceholders(codeNode.Spans);
                    break;
                case MarkdownImageNode imageNode:
                    ValidatePlaceholders(imageNode.Path, imageNode.LineNumber);
                    ValidatePlaceholders(imageNode.Alt, imageNode.LineNumber);
                    ValidateLinkPlaceholders(imageNode.Link);
                    ValidateSpanPlaceholders(imageNode.Caption);
                    break;
                case MarkdownThematicBreakNode:
                    break;
                case MarkdownTableNode tableNode:
                    ValidateTable(tableNode);
                    break;
                case MarkdownQuoteNode quoteNode:
                    ValidateStaticNodes(quoteNode.Children);
                    break;
                case MarkdownListNode listNode:
                    foreach (var item in listNode.Items)
                    {
                        ValidateStaticNodes(item.Children);
                    }

                    break;
                default:
                    throw CreateBindingException(node.LineNumber, $"Unsupported node '{node.GetType().Name}'.");
            }
        }
    }

    private void ValidateTable(MarkdownTableNode node)
    {
        ValidateTableShape(node, headerRow: true, dataDriven: false);
        ValidateTablePlaceholders(node);
    }

    // A header row needs every header cell; a data-driven table has exactly one body row, its template row.
    private void ValidateTableShape(MarkdownTableNode node, bool headerRow, bool dataDriven)
    {
        if (headerRow && node.Columns.Any(column => column.Header.Count == 0))
        {
            throw CreateBindingException(
                node.LineNumber,
                "A pipe table's header cells can't be empty (or hide the header row with ':::table header=false').");
        }

        if (dataDriven && node.Rows.Count != 1)
        {
            throw CreateBindingException(
                node.Rows.Count > 1 ? node.Rows[1].LineNumber : node.LineNumber,
                $"A data-driven table (rowsFrom) has exactly one body row, the row repeated for each item, not {node.Rows.Count}.");
        }

        if (node.Rows.Count == 0)
        {
            throw CreateBindingException(node.LineNumber, "A pipe table needs at least one row below its delimiter row.");
        }
    }

    private void ValidateTablePlaceholders(MarkdownTableNode node)
    {
        foreach (var column in node.Columns)
        {
            ValidateSpanPlaceholders(column.Header);
        }

        foreach (var cell in node.Rows.SelectMany(row => row.Cells))
        {
            ValidateSpanPlaceholders(cell);
        }
    }

    // Only placeholders: literal text may hold braces (from escapes), and leftover '{{' or '}}' failed in the parser.
    private void ValidateSpanPlaceholders(IReadOnlyList<TemplateSpan> spans)
    {
        foreach (var span in spans)
        {
            if (span.Kind == TemplateSpanKind.Placeholder)
            {
                ValidatePlaceholders(span.Text, span.LineNumber);
            }

            ValidateLinkPlaceholders(span.Link);
        }
    }

    private void ValidateLinkPlaceholders(TemplateLink? link)
    {
        foreach (var (isPlaceholder, text) in link?.Destination ?? [])
        {
            if (isPlaceholder)
            {
                ValidatePlaceholders(text, link!.LineNumber);
            }
        }
    }

    private void ValidateDirectivePlaceholders(MarkdownDirectiveNode node)
    {
        if (node.Spans is { } spans)
        {
            ValidateSpanPlaceholders(spans);
        }

        if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            var image = ParseImageDirectiveOptions(node);
            ValidatePlaceholders(image.Path, node.LineNumber);
            ValidatePlaceholders(image.Alt ?? string.Empty, node.LineNumber);
            ValidatePlaceholders(node.Attributes.GetValueOrDefault("link") ?? string.Empty, node.LineNumber);
        }
        else if (node.Table is { } table)
        {
            ValidateTablePlaceholders(table);
        }
    }

    /// <summary>
    /// Parses the filter of every placeholder in <paramref name="text"/>, so unknown filters fail now, and rejects a
    /// <c>{{</c> or <c>}}</c> that isn't part of a placeholder (it would otherwise print literally).
    /// </summary>
    private void ValidatePlaceholders(string text, int lineNumber)
    {
        foreach (Match match in PlaceholderPattern().Matches(text))
        {
            if (!match.Groups["filter"].Success || _filters.ContainsKey(match.Groups["filter"].Value))
            {
                continue;
            }

            try
            {
                _filters[match.Groups["filter"].Value] = PlaceholderFilter.Parse(match.Groups["filter"].Value);
            }
            catch (FormatException ex)
            {
                throw CreateBindingException(lineNumber, $"Placeholder '{match.Value}': {ex.Message}");
            }
        }

        if (FindMalformedPlaceholder(text) is { } fragment)
        {
            throw CreateBindingException(lineNumber, MalformedPlaceholderMessage(fragment));
        }
    }

    internal static string MalformedPlaceholderMessage(string fragment) =>
        $"Malformed placeholder '{fragment}'. A placeholder is {{{{ path }}}} or {{{{ path | filter:argument }}}}, " +
        "with a path of letters, digits, '_', '-' and '.'; write '\\{{' and '\\}}' for literal '{{' and '}}'.";

    /// <summary>The text around the first <c>{{</c> or <c>}}</c> outside a placeholder, or <see langword="null"/>.</summary>
    internal static string? FindMalformedPlaceholder(string text)
    {
        const int MaxFragmentLength = 40;

        // Blank out the placeholders and escaped braces, keeping offsets, so only leftover braces remain.
        var remainder = PlaceholderPattern().Replace(text, match => new string(' ', match.Length));
        var open = remainder.IndexOf("{{", StringComparison.Ordinal);
        var close = remainder.IndexOf("}}", StringComparison.Ordinal);
        if (open < 0 && close < 0)
        {
            return null;
        }

        if (open >= 0 && (close < 0 || open < close))
        {
            var closing = remainder.IndexOf("}}", open + 2, StringComparison.Ordinal);
            var end = closing < 0 ? text.Length : closing + 2;
            return text[open..Math.Min(end, open + MaxFragmentLength)].TrimEnd();
        }

        // A stray '}}': show it with the word before it.
        var start = close;
        while (start > 0 && char.IsWhiteSpace(text[start - 1]))
        {
            start--;
        }

        while (start > 0 && !char.IsWhiteSpace(text[start - 1]) && close - start < MaxFragmentLength)
        {
            start--;
        }

        return text[start..(close + 2)];
    }

    private void ValidateDirectiveConfiguration(MarkdownDirectiveNode node)
    {
        if (node.Name.Equals("paragraph", StringComparison.OrdinalIgnoreCase))
        {
            ParseParagraphDirectiveOptions(node);
            if (string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'paragraph' needs text.");
            }

            return;
        }

        if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            ParseImageDirectiveOptions(node);
            return;
        }

        if (node.Name.Equals("divider", StringComparison.OrdinalIgnoreCase))
        {
            DividerBlock(node);
            if (!string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'divider' does not accept body content: put a text to print instead of the line in its text attribute.");
            }

            return;
        }

        if (node.Name.Equals("spacer", StringComparison.OrdinalIgnoreCase))
        {
            ParseSpacerDirectiveOptions(node);
            return;
        }

        if (node.Name.Equals("pagebreak", StringComparison.OrdinalIgnoreCase))
        {
            EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["pagebreak"]);
            ParsePageSide(node);
            if (!string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'pageBreak' does not accept body content.");
            }

            return;
        }

        if (node.Name.Equals("page", StringComparison.OrdinalIgnoreCase))
        {
            EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["page"]);
            PageBlock(node);
            if (!string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'page' does not accept body content: it sets the page it is on.");
            }

            return;
        }

        if (node.Name.Equals("toc", StringComparison.OrdinalIgnoreCase))
        {
            ParseTocLevels(node);
            if (!string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'toc' does not accept body content: it lists the headings after it.");
            }

            return;
        }

        if (node.Name.Equals("footnotes", StringComparison.OrdinalIgnoreCase))
        {
            EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["footnotes"]);
            if (!string.IsNullOrWhiteSpace(node.Body))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'footnotes' does not accept body content: it prints the notes referenced before it.");
            }

            if (_definition.Page?.Footnotes == DocumentFootnotes.Page)
            {
                throw CreateBindingException(node.LineNumber, "Directive 'footnotes' has no notes to print: page.footnotes: page prints them at the bottom of the pages. Remove the directive, or set page.footnotes: end.");
            }

            return;
        }

        if (node.Name.Equals("table", StringComparison.OrdinalIgnoreCase))
        {
            ParseTableDirectiveOptions(node);
            return;
        }

        throw CreateBindingException(node.LineNumber, $"Unsupported directive '{node.Name}'.");
    }

    private void BindNodes(
        IReadOnlyList<MarkdownTemplateNode> nodes,
        BindingContext context,
        List<DocumentBlockSpec> blocks,
        List<int> blockLines,
        IReadOnlyList<DocumentContainerSpec>? containers)
    {
        // Extra lines of a node that bound to no block (an empty paragraph, a false :::if) go to the next block.
        var pendingExtraLines = 0;
        foreach (var node in nodes)
        {
            var count = blocks.Count;
            pendingExtraLines = Math.Max(pendingExtraLines, node.ExtraLinesBefore);
            BindNode(node, context, blocks, blockLines, containers);
            if (blocks.Count > count && pendingExtraLines > 0)
            {
                blocks[count].ExtraLinesBefore = pendingExtraLines;
                pendingExtraLines = 0;
            }
        }
    }

    private void BindNode(
        MarkdownTemplateNode node,
        BindingContext context,
        List<DocumentBlockSpec> blocks,
        List<int> blockLines,
        IReadOnlyList<DocumentContainerSpec>? containers)
    {
        switch (node)
        {
            case MarkdownParagraphNode paragraphNode:
                {
                    var spans = BindSpans(paragraphNode.Spans, context);
                    var text = string.Concat(spans.Select(span => span.Text));
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        return;
                    }

                    blocks.Add(new DocumentBlockSpec
                    {
                        Type = DocumentBlockTypes.Paragraph,
                        Text = text,
                        Spans = spans,
                        Containers = containers
                    });
                    blockLines.Add(paragraphNode.LineNumber);
                    break;
                }
            case MarkdownHeadingNode headingNode:
                {
                    var spans = BindSpans(headingNode.Spans, context);
                    var text = string.Concat(spans.Select(span => span.Text));
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        return;
                    }

                    blocks.Add(new DocumentBlockSpec
                    {
                        Type = DocumentBlockTypes.Heading,
                        Text = text,
                        Spans = spans,
                        Level = headingNode.Level,
                        Id = headingNode.Id,
                        Look = headingNode.Look,
                        Alignment = headingNode.Look?.Alignment,
                        Containers = containers
                    });
                    blockLines.Add(headingNode.LineNumber);
                    break;
                }
            case MarkdownDirectiveNode directiveNode:
                {
                    var block = BindDirective(directiveNode, context);
                    // A paragraph whose values are all empty draws nothing, as a Markdown paragraph does.
                    if (block.Type == DocumentBlockTypes.Paragraph && string.IsNullOrWhiteSpace(block.Text))
                    {
                        return;
                    }

                    block.Containers ??= containers;
                    blocks.Add(block);
                    blockLines.Add(directiveNode.LineNumber);
                    if (block.Type == DocumentBlockTypes.Image)
                    {
                        AddCaption(directiveNode.Spans ?? [], directiveNode.LineNumber, context, blocks, blockLines, containers);
                    }

                    break;
                }
            case MarkdownEachNode eachNode:
                {
                    // The blocks once per item, each bound in the item first, then the enclosing items, then the record.
                    var scopes = ItemScopes(eachNode, context);
                    if (eachNode.Children is [MarkdownListNode list])
                    {
                        // A list alone repeats its items: one list, not a list per item.
                        BindList(list, [.. scopes.SelectMany(scope => list.Items.Select(item => (item, scope)))], blocks, blockLines, containers);
                        break;
                    }

                    foreach (var scope in scopes)
                    {
                        BindNodes(eachNode.Children, scope, blocks, blockLines, containers);
                    }

                    break;
                }
            case MarkdownGroupNode groupNode:
                {
                    var first = blocks.Count;
                    BindNodes(groupNode.Children, context, blocks, blockLines, containers);

                    // One group per time the node is bound (in a :::each), so its blocks only stay with each other.
                    var group = new DocumentGroupSpec(groupNode.Group.KeepTogether, groupNode.Group.KeepWithNext);
                    foreach (var block in blocks.Skip(first))
                    {
                        block.Groups = [group, .. block.Groups];
                    }

                    break;
                }
            case MarkdownColumnsNode columnsNode:
                {
                    var row = new DocumentColumnsSpec(columnsNode.GapCm, columnsNode.Alignment);
                    foreach (var (column, scope) in ColumnsOf(columnsNode.Children, context).ToList())
                    {
                        var container = new DocumentContainerSpec { Kind = DocumentContainerKind.Column, Columns = row, WidthCm = column.WidthCm };
                        row.Columns.Add(container);
                        BindNodes(column.Children, scope, blocks, blockLines, [.. containers ?? [], container]);
                    }

                    break;
                }
            case MarkdownIfNode ifNode:
                if (EvaluateCondition(ifNode.Condition, context, ifNode.LineNumber))
                {
                    BindNodes(ifNode.Children, context, blocks, blockLines, containers);
                }

                break;
            case MarkdownThematicBreakNode breakNode:
                blocks.Add(new DocumentBlockSpec { Type = DocumentBlockTypes.Divider, Containers = containers });
                blockLines.Add(breakNode.LineNumber);
                break;
            case MarkdownImageNode imageNode:
                {
                    var dataPaths = new List<string>();
                    blocks.Add(new DocumentBlockSpec
                    {
                        Type = DocumentBlockTypes.Image,
                        ImagePath = Interpolate(imageNode.Path, context, imageNode.LineNumber, dataPaths),
                        ImagePathFromData = ContainsPlaceholder(imageNode.Path),
                        AltText = Interpolate(imageNode.Alt, context, imageNode.LineNumber),
                        Link = imageNode.Link is { } link ? BindLink(link, context) : null,
                        DataPaths = dataPaths,
                        Containers = containers
                    });
                    blockLines.Add(imageNode.LineNumber);

                    AddCaption(imageNode.Caption, imageNode.LineNumber, context, blocks, blockLines, containers);
                    break;
                }
            case MarkdownCodeNode codeNode:
                {
                    // An empty code block still shows its (empty) box.
                    var spans = BindSpans(codeNode.Spans, context);
                    var text = string.Concat(spans.Select(span => span.Text));
                    blocks.Add(new DocumentBlockSpec
                    {
                        Type = DocumentBlockTypes.Code,
                        Text = text,
                        TextSegments = SourceSegments.Concat(spans.Select(span => (span.Text.Length, span.Segments))),
                        Containers = containers
                    });
                    blockLines.Add(codeNode.LineNumber);
                    break;
                }
            case MarkdownTableNode tableNode:
                blocks.Add(BindTable(tableNode, context, containers));
                blockLines.Add(tableNode.LineNumber);
                break;
            case MarkdownQuoteNode quoteNode:
                BindNodes(quoteNode.Children, context, blocks, blockLines, [.. containers ?? [], new DocumentContainerSpec { Kind = DocumentContainerKind.Quote }]);
                break;
            case MarkdownListNode listNode:
                BindList(listNode, [.. listNode.Items.Select(item => (item, context))], blocks, blockLines, containers);
                break;
            default:
                throw CreateBindingException(node.LineNumber, $"Unsupported node '{node.GetType().Name}'.");
        }
    }

    // The columns of a :::columns for this record: those of an :::if that holds, and those of an :::each per item.
    private IEnumerable<(MarkdownColumnNode Column, BindingContext Context)> ColumnsOf(IReadOnlyList<MarkdownTemplateNode> nodes, BindingContext context)
    {
        foreach (var node in nodes)
        {
            var inner = node switch
            {
                MarkdownIfNode ifNode => EvaluateCondition(ifNode.Condition, context, ifNode.LineNumber) ? ColumnsOf(ifNode.Children, context) : [],
                MarkdownEachNode eachNode => ItemScopes(eachNode, context).SelectMany(scope => ColumnsOf(eachNode.Children, scope)),
                MarkdownColumnNode column => [(column, context)],
                _ => throw CreateBindingException(node.LineNumber, $"Unsupported node '{node.GetType().Name}'."),
            };
            foreach (var column in inner)
            {
                yield return column;
            }
        }
    }

    private List<BindingContext> ItemScopes(MarkdownEachNode node, BindingContext context)
    {
        var items = ResolveArray(node.From, context, node.LineNumber, "Repeated blocks source");
        var fields = DeclaredItemFields(node.From, context);
        var path = new BoundPath(PathOf(node.From), context.Root, context.Item);
        return [.. items.EnumerateArray().Select((item, index) => context.Enter(item, fields, new ItemPath(path, index)))];
    }

    // A pipe table: its cells keep their plain text (Header, Rows) next to their styled spans. Its rows are static, or,
    // with rowsFrom on its :::table, its one body row is bound to each item (the item first, then the record).
    private DocumentBlockSpec BindTable(
        MarkdownTableNode node,
        BindingContext context,
        IReadOnlyList<DocumentContainerSpec>? containers,
        TableDirectiveOptions? options = null,
        int directiveLine = 0)
    {
        var columns = node.Columns
            .Select((column, index) =>
            {
                var header = BindSpans(column.Header, context);
                return new DocumentTableColumnSpec
                {
                    Header = PlainText(header),
                    HeaderSpans = header,
                    Align = column.Align,
                    WidthCm = options is null ? null : WidthOf(options.Value, index)
                };
            })
            .ToList();
        var itemFields = options?.RowsFrom is { } source ? DeclaredItemFields(source, context) : null;
        var rowsPath = options?.RowsFrom is { } from ? new BoundPath(PathOf(from), context.Root, context.Item) : null;
        var cells = options?.RowsFrom is { } rowsFrom
            ? ResolveArray(rowsFrom, context, directiveLine, "Table rows source").EnumerateArray()
                .Select((item, row) =>
                {
                    var scope = context.Enter(item, itemFields, new ItemPath(rowsPath!, row));
                    return node.Rows[0].Cells.Select(cell => BindSpans(cell, scope)).ToList();
                })
                .ToList()
            : node.Rows
                .Select(row => row.Cells.Select(cell => BindSpans(cell, context)).ToList())
                .ToList();
        return new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Table,
            Columns = columns,
            Rows = cells.Select(row => row.Select(PlainText).ToList()).ToList(),
            CellSpans = cells,
            Zebra = options?.Zebra,
            HeaderRow = options?.HeaderRow,
            Borders = options?.Borders,
            SplitRows = options?.SplitRows,
            KeepTogether = options?.KeepTogether,
            KeepWithNext = options?.KeepWithNext,
            Containers = containers
        };
    }

    private static double? WidthOf(TableDirectiveOptions options, int column) =>
        options.Widths is { } widths && column < widths.Count ? widths[column] : null;

    // The array of a rowsFrom or a :::each (what: how messages name it); an optional array that is null is empty.
    private JsonElement ResolveArray(string rowsFrom, BindingContext context, int lineNumber, string what)
    {
        if (!TryResolvePath(rowsFrom, context, out var rowsSource))
        {
            throw CreateBindingException(
                lineNumber,
                context.Record,
                $"{what} '{rowsFrom}' could not be resolved." + SuggestField(rowsFrom, context));
        }

        // An optional array (declared with '?') that is null gives no rows.
        if (rowsSource.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined && IsMissingOptional(rowsFrom, context))
        {
            return EmptyArray;
        }

        if (rowsSource.ValueKind != JsonValueKind.Array)
        {
            throw CreateBindingException(lineNumber, context.Record, $"{what} '{rowsFrom}' must resolve to a JSON array.");
        }

        return rowsSource;
    }

    private static string PlainText(List<DocumentSpanSpec> spans) =>
        spans.Count == 1 ? spans[0].Text : string.Concat(spans.Select(span => span.Text));

    // Every item gets its marker; an item without content (or whose content binds to nothing) is an empty item, so its
    // marker still shows.
    // One list of the given items, each bound in its own context (a :::each around a list repeats its items).
    private void BindList(
        MarkdownListNode node,
        IReadOnlyList<(MarkdownListItemNode Item, BindingContext Context)> items,
        List<DocumentBlockSpec> blocks,
        List<int> blockLines,
        IReadOnlyList<DocumentContainerSpec>? containers)
    {
        var markers = items
            .Select((_, index) => node.Ordered
                ? $"{(node.Start + (long)index).ToString(CultureInfo.InvariantCulture)}{node.Delimiter}"
                : node.Level % 2 == 1 ? "\u2022" : "\u2013")
            .ToArray();
        var list = new DocumentListSpec { Tight = node.Tight, Markers = markers };
        for (var index = 0; index < items.Count; index++)
        {
            var (template, context) = items[index];
            var item = new DocumentContainerSpec { Kind = DocumentContainerKind.ListItem, Marker = markers[index], List = list };
            IReadOnlyList<DocumentContainerSpec> itemContainers = [.. containers ?? [], item];
            var count = blocks.Count;
            BindNodes(template.Children, context, blocks, blockLines, itemContainers);
            if (blocks.Count == count)
            {
                blocks.Add(new DocumentBlockSpec { Type = DocumentBlockTypes.EmptyItem, Containers = itemContainers });
                blockLines.Add(template.LineNumber);
            }

            blocks[count].ExtraLinesBefore = Math.Max(blocks[count].ExtraLinesBefore, template.ExtraLinesBefore);
        }
    }

    /// <summary>
    /// Binds inline spans: literal text as is, a placeholder's value as literal text in its span's style (never Markdown),
    /// a hard line break as <c>\n</c>. Neighbouring pieces with the same style and link become one span. With
    /// <c>markdown.breaks</c>, a line of only placeholders that binds to blank text is left out with its line break.
    /// </summary>
    private List<DocumentSpanSpec> BindSpans(IReadOnlyList<TemplateSpan> spans, BindingContext context)
    {
        var paths = new BoundPath?[spans.Count];
        var bound = new string[spans.Count];
        for (var index = 0; index < bound.Length; index++)
        {
            var span = spans[index];
            switch (span.Kind)
            {
                case TemplateSpanKind.Placeholder:
                    var text = TextOf(span.Text);
                    bound[index] = Interpolate(text, context, span.LineNumber);
                    paths[index] = text.FirstPath is { } path ? new BoundPath(path, context.Root, context.Item) : null;
                    break;
                case TemplateSpanKind.LineBreak:
                    bound[index] = "\n";
                    break;
                default:
                    bound[index] = span.Text;
                    break;
            }
        }

        if (_definition.Markdown.Breaks)
        {
            DropEmptyPlaceholderLines(spans, bound);
        }

        var result = new List<DocumentSpanSpec>(spans.Count);
        Dictionary<TemplateLink, string>? links = null;
        for (var index = 0; index < spans.Count; index++)
        {
            var span = spans[index];
            var text = bound[index];
            if (text.Length == 0)
            {
                continue;
            }

            if (span.Kind == TemplateSpanKind.FootnoteReference)
            {
                result.Add(new DocumentSpanSpec
                {
                    Text = span.Text,
                    Bold = span.Style.HasFlag(TemplateSpanStyle.Bold),
                    Italic = span.Style.HasFlag(TemplateSpanStyle.Italic),
                    Superscript = true,
                    FootnoteLabel = span.Text,
                });
                continue;
            }

            string? link = null;
            if (span.Link is { } templateLink && links?.TryGetValue(templateLink, out link) != true)
            {
                link = BindLink(templateLink, context);
                links ??= new(ReferenceEqualityComparer.Instance);
                links[templateLink] = link;
            }

            var bold = span.Style.HasFlag(TemplateSpanStyle.Bold);
            var italic = span.Style.HasFlag(TemplateSpanStyle.Italic);
            var code = span.Style.HasFlag(TemplateSpanStyle.Code);
            IReadOnlyList<SourceSegment> segments = paths[index] is { } source ? [new SourceSegment(0, text.Length, source)] : [];
            if (result is [.., { FootnoteLabel: null } last] && last.Bold == bold && last.Italic == italic && last.Code == code && last.Link == link)
            {
                result[^1] = new DocumentSpanSpec
                {
                    Text = last.Text + text,
                    Bold = bold,
                    Italic = italic,
                    Code = code,
                    Link = link,
                    Segments = SourceSegments.Concat([(last.Text.Length, last.Segments), (text.Length, segments)])
                };
                continue;
            }

            result.Add(new DocumentSpanSpec { Text = text, Bold = bold, Italic = italic, Code = code, Link = link, Segments = segments });
        }

        return result;
    }

    // Clears, in bound, each line (the spans between line breaks) made of placeholders and blank text that bound to
    // blank text, with the line break after it (or, for the last line, before it). A line with literal text stays.
    private static void DropEmptyPlaceholderLines(IReadOnlyList<TemplateSpan> spans, string[] bound)
    {
        var start = 0;
        for (var end = 0; end <= spans.Count; end++)
        {
            if (end < spans.Count && spans[end].Kind != TemplateSpanKind.LineBreak)
            {
                continue;
            }

            var lineHasBreak = end < spans.Count || start > 0;
            if (lineHasBreak && IsEmptyPlaceholderLine(spans, bound, start, end))
            {
                for (var i = start; i < end; i++)
                {
                    bound[i] = string.Empty;
                }

                if (end < spans.Count)
                {
                    bound[end] = string.Empty;
                }
                else
                {
                    // The last line: drop the nearest break before it that is still there (empty lines before it
                    // took their own breaks already).
                    for (var i = start - 1; i >= 0; i--)
                    {
                        if (spans[i].Kind == TemplateSpanKind.LineBreak && bound[i].Length != 0)
                        {
                            bound[i] = string.Empty;
                            break;
                        }
                    }
                }
            }

            start = end + 1;
        }
    }

    private static bool IsEmptyPlaceholderLine(IReadOnlyList<TemplateSpan> spans, string[] bound, int start, int end)
    {
        var hasPlaceholder = false;
        for (var i = start; i < end; i++)
        {
            if (spans[i].Kind == TemplateSpanKind.Placeholder)
            {
                hasPlaceholder = true;
            }
            else if (!string.IsNullOrWhiteSpace(spans[i].Text))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(bound[i]))
            {
                return false;
            }
        }

        return hasPlaceholder;
    }

    // The destination with its placeholders bound; a scheme that comes from the data is checked here.
    private string BindLink(TemplateLink link, BindingContext context)
    {
        var destination = string.Concat(link.Destination.Select(part =>
            part.IsPlaceholder ? Interpolate(part.Text, context, link.LineNumber) : part.Text));
        if (link.SchemeFromData &&
            !MarkdownBodyCompiler.HasSupportedScheme(destination, out var scheme) &&
            !MarkdownBodyCompiler.IsInternal(destination))
        {
            var found = scheme.Length == 0 ? "no scheme" : $"the scheme '{scheme}'";
            throw CreateBindingException(
                link.LineNumber,
                context.Record,
                $"Link to '{destination}' has {found}: only http, https and mailto links are supported.");
        }

        // PDF (and PDF/A) strings hold at most 32767 bytes; percent-encoding can triple a character.
        if (destination.Length > MaxLinkLength)
        {
            throw CreateBindingException(
                link.LineNumber,
                context.Record,
                $"Link to '{destination[..40]}...' is {destination.Length} characters long; a link may have at most {MaxLinkLength}.");
        }

        return destination;
    }

    // An image's caption (its title, or the body of a :::image): a paragraph in the caption style, kept with the image.
    private void AddCaption(
        IReadOnlyList<TemplateSpan> spans,
        int lineNumber,
        BindingContext context,
        List<DocumentBlockSpec> blocks,
        List<int> blockLines,
        IReadOnlyList<DocumentContainerSpec>? containers)
    {
        var caption = BindSpans(spans, context);
        if (string.IsNullOrWhiteSpace(PlainText(caption)))
        {
            return;
        }

        blocks.Add(new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Paragraph,
            Text = PlainText(caption),
            Spans = caption,
            Caption = true,
            Containers = containers
        });
        blockLines.Add(lineNumber);
    }

    private DocumentBlockSpec BindDirective(MarkdownDirectiveNode node, BindingContext context)
    {
        if (node.Name.Equals("paragraph", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseParagraphDirectiveOptions(node);
            var spans = BindSpans(node.Spans ?? [], context);

            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Paragraph,
                Text = string.Concat(spans.Select(span => span.Text)),
                Spans = spans,
                LeftCm = options.LeftCm,
                TopCm = options.TopCm,
                WidthCm = options.WidthCm,
                HeightCm = options.HeightCm,
                Border = options.Border,
                PaddingCm = options.PaddingCm,
                Look = options.Look,
                Alignment = options.Look?.Alignment,
                Pages = options.Pages,
                KeepTogether = options.KeepTogether,
                KeepWithNext = options.KeepWithNext
            };
        }

        if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseImageDirectiveOptions(node);
            var dataPaths = new List<string>();
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Image,
                ImagePath = Interpolate(options.Path, context, node.LineNumber, dataPaths),
                ImagePathFromData = ContainsPlaceholder(options.Path),
                AltText = options.Alt is null ? null : Interpolate(options.Alt, context, node.LineNumber),
                Link = options.Link is { } link ? BindLink(link, context) : null,
                DataPaths = dataPaths,
                LeftCm = options.LeftCm,
                TopCm = options.TopCm,
                WidthCm = options.WidthCm,
                HeightCm = options.HeightCm,
                KeepAspectRatio = options.KeepAspectRatio,
                Look = options.Look,
                Alignment = options.Look?.Alignment,
                Pages = options.Pages,
                KeepWithNext = options.KeepWithNext,
                Float = options.Float is "true" or "section",
                FloatInSection = options.Float == "section"
            };
        }

        if (node.Name.Equals("spacer", StringComparison.OrdinalIgnoreCase))
        {
            var options = ParseSpacerDirectiveOptions(node);
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Spacer,
                SpacingCm = options.SpacingCm
            };
        }

        if (node.Name.Equals("pagebreak", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.PageBreak,
                Side = ParsePageSide(node)
            };
        }

        if (node.Name.Equals("page", StringComparison.OrdinalIgnoreCase))
        {
            return PageBlock(node);
        }

        if (node.Name.Equals("toc", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec { Type = DocumentBlockTypes.Toc, Level = ParseTocLevels(node) };
        }

        if (node.Name.Equals("footnotes", StringComparison.OrdinalIgnoreCase))
        {
            return new DocumentBlockSpec { Type = DocumentBlockTypes.Footnotes };
        }

        if (node.Name.Equals("divider", StringComparison.OrdinalIgnoreCase))
        {
            return DividerBlock(node);
        }

        if (node.Name.Equals("table", StringComparison.OrdinalIgnoreCase))
        {
            return BindTable(node.Table!, context, null, ParseTableDirectiveOptions(node), node.LineNumber);
        }

        throw CreateBindingException(node.LineNumber, $"Unsupported directive '{node.Name}'.");
    }

    private ParagraphDirectiveOptions ParseParagraphDirectiveOptions(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["paragraph"]);

        var left = ParseNullableDoubleAttribute(node, "left");
        var top = ParseNullableDoubleAttribute(node, "top");
        return new ParagraphDirectiveOptions(
            left,
            top,
            ParseNullableDoubleAttribute(node, "width"),
            ParseNullableDoubleAttribute(node, "height"),
            ParseNullableBooleanAttribute(node, "border"),
            ParseNullableDoubleAttribute(node, "padding"),
            ParseLook(node, MarkdownTemplateParser.ParagraphProperties, positioned: left is not null && top is not null),
            ParsePagesAttribute(node, positioned: left is not null && top is not null),
            ParseFlowAttribute(node, "keepTogether", positioned: left is not null && top is not null),
            ParseFlowAttribute(node, "keepWithNext", positioned: left is not null && top is not null));
    }

    private DocumentBlockSpec DividerBlock(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["divider"]);
        return new DocumentBlockSpec
        {
            Type = DocumentBlockTypes.Divider,
            Look = ParseLook(node, MarkdownTemplateParser.DirectiveAttributes["divider"], positioned: false)
        };
    }

    // The style properties a directive sets itself, with the values the styles take.
    private DocumentStyleSpec? ParseLook(MarkdownDirectiveNode node, IEnumerable<string> properties, bool positioned)
    {
        DocumentStyleSpec? look = null;
        foreach (var name in properties)
        {
            if (!TryGetAttribute(node.Attributes, out var value, name))
            {
                continue;
            }

            if (positioned && name is "spaceBefore" or "spaceAfter")
            {
                throw CreateBindingException(
                    node.LineNumber,
                    $"Directive '{node.Name}' attribute '{name}' is for the flow: a block at a fixed position (left and top) has no space around it.");
            }

            if (positioned && name == "firstLineIndent")
            {
                throw CreateBindingException(
                    node.LineNumber,
                    $"Directive '{node.Name}' attribute '{name}' is for the flow: a block at a fixed position (left and top) follows no other paragraph.");
            }

            look = MarkdownTemplateParser.ParseStyleValue(name, value, node.LineNumber, _templateName, $"Directive '{node.Name}' attribute '{name}'").Over(look);
        }

        return look;
    }

    // An attribute about page breaks: a block at a fixed position has none.
    private bool? ParseFlowAttribute(MarkdownDirectiveNode node, string name, bool positioned)
    {
        var value = ParseNullableBooleanAttribute(node, name);
        return value is null || !positioned
            ? value
            : throw CreateBindingException(
                node.LineNumber,
                $"Directive '{node.Name}' attribute '{name}' is for the flow: a block at a fixed position (left and top) never breaks over pages.");
    }

    private string? ParseFloat(MarkdownDirectiveNode node, bool positioned)
    {
        if (ParseNullableStringAttribute(node, "float") is not { } value)
        {
            return null;
        }

        var known = MarkdownTemplateParser.FloatValues.FirstOrDefault(known => known.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw CreateBindingException(node.LineNumber, $"Directive 'image' attribute 'float' takes {string.Join(", ", MarkdownTemplateParser.FloatValues)}, not '{value}'.");
        return !positioned
            ? known
            : throw CreateBindingException(node.LineNumber, "Directive 'image' attribute 'float' is for the flow: a block at a fixed position (left and top) never breaks over pages.");
    }

    // pages=this|all|following: only a block at a fixed position can repeat on later pages.
    private string? ParsePagesAttribute(MarkdownDirectiveNode node, bool positioned)
    {
        var pages = ParseNullableStringAttribute(node, "pages");
        if (pages is null)
        {
            return null;
        }

        if (!MarkdownTemplateParser.PagesValues.Contains(pages, StringComparer.OrdinalIgnoreCase))
        {
            throw CreateBindingException(
                node.LineNumber,
                $"Directive '{node.Name}' attribute 'pages' must be one of {string.Join(", ", MarkdownTemplateParser.PagesValues)}, not '{pages}'.");
        }

        if (!positioned)
        {
            throw CreateBindingException(
                node.LineNumber,
                $"Directive '{node.Name}' attribute 'pages' needs a fixed position: set left and top.");
        }

        return pages.ToLowerInvariant();
    }

    private ImageDirectiveOptions ParseImageDirectiveOptions(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["image"]);

        if (!TryGetAttribute(node.Attributes, out var path, "path") || string.IsNullOrWhiteSpace(path))
        {
            throw CreateBindingException(node.LineNumber, "Directive 'image' requires a non-empty path attribute.");
        }

        var left = ParseNullableDoubleAttribute(node, "left");
        var top = ParseNullableDoubleAttribute(node, "top");
        if (left is not null && top is not null && !string.IsNullOrWhiteSpace(node.Body))
        {
            throw CreateBindingException(
                node.LineNumber,
                "Directive 'image' takes a caption (its body) only in the flow: put the text of an image at a fixed position in a ':::paragraph' with its own left and top.");
        }

        var keepWithNext = ParseFlowAttribute(node, "keepWithNext", positioned: left is not null && top is not null);
        var floating = ParseFloat(node, positioned: left is not null && top is not null);
        if (floating is "true" or "section" && keepWithNext == true)
        {
            throw CreateBindingException(node.LineNumber, "Directive 'image' takes float or keepWithNext, not both: a floating image moves away from the block after it.");
        }

        return new ImageDirectiveOptions(
            path,
            left,
            top,
            ParseNullableDoubleAttribute(node, "width"),
            ParseNullableDoubleAttribute(node, "height"),
            ParseNullableBooleanAttribute(node, "keepAspectRatio"),
            ParseLook(node, DocumentStyles.PropertiesOf("image")!, positioned: left is not null && top is not null),
            ParseNullableStringAttribute(node, "alt"),
            ParseLinkAttribute(node),
            ParsePagesAttribute(node, positioned: left is not null && top is not null),
            keepWithNext,
            floating);
    }

    // The destination of a click on the image, with the rules of a link in the text.
    private TemplateLink? ParseLinkAttribute(MarkdownDirectiveNode node)
    {
        if (!TryGetAttribute(node.Attributes, out var written, "link"))
        {
            return null;
        }

        written = written.Trim();
        var parts = new List<(bool IsPlaceholder, string Text)>();
        var end = 0;
        foreach (Match match in PlaceholderPattern().Matches(written))
        {
            if (match.Index > end)
            {
                parts.Add((false, written[end..match.Index]));
            }

            parts.Add((true, match.Value));
            end = match.Index + match.Length;
        }

        if (end < written.Length)
        {
            parts.Add((false, written[end..]));
        }

        return MarkdownBodyCompiler.CreateLink(parts, written, node.LineNumber, message => CreateBindingException(node.LineNumber, message));
    }

    private SpacerDirectiveOptions ParseSpacerDirectiveOptions(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["spacer"]);

        var spacing = ParseNullableDoubleAttribute(node, "height");
        if (spacing is null)
        {
            throw CreateBindingException(node.LineNumber, "Directive 'spacer' needs a height (in cm).");
        }

        if (!string.IsNullOrWhiteSpace(node.Body))
        {
            throw CreateBindingException(node.LineNumber, "Directive 'spacer' does not accept body content.");
        }

        return new SpacerDirectiveOptions(spacing.Value);
    }

    private TableDirectiveOptions ParseTableDirectiveOptions(MarkdownDirectiveNode node) =>
        ParsePipeTableDirectiveOptions(node, node.Table!);

    // A :::table around a pipe table: rowsFrom is optional (without it the rows are static), widths sets the columns.
    private TableDirectiveOptions ParsePipeTableDirectiveOptions(MarkdownDirectiveNode node, MarkdownTableNode table)
    {
        EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["table"]);

        string? rowsFrom = null;
        if (TryGetAttribute(node.Attributes, out var value, "rowsFrom"))
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw CreateBindingException(node.LineNumber, "Directive 'table' attribute 'rowsFrom' can't be empty.");
            }

            rowsFrom = value.Trim();
        }

        var headerRow = ParseNullableBooleanAttribute(node, "header");
        ValidateTableShape(table, headerRow != false, rowsFrom is not null);
        return new TableDirectiveOptions(
            rowsFrom,
            ParseNullableBooleanAttribute(node, "zebra"),
            headerRow,
            ParseTableBorders(node),
            ParseTableWidths(node, table.Columns.Count),
            ParseNullableBooleanAttribute(node, "splitRows"),
            ParseNullableBooleanAttribute(node, "keepTogether"),
            ParseNullableBooleanAttribute(node, "keepWithNext"));
    }

    private string? ParseTableBorders(MarkdownDirectiveNode node)
    {
        var borders = ParseNullableStringAttribute(node, "borders");
        if (borders is not null && !TableBorderValues.Contains(borders, StringComparer.OrdinalIgnoreCase))
        {
            throw CreateBindingException(
                node.LineNumber,
                $"Directive 'table' attribute 'borders' must be one of {string.Join(", ", TableBorderValues)}, not '{borders}'.");
        }

        return borders?.ToLowerInvariant();
    }

    // Column widths in cm, separated by spaces; '*' (or a column without an entry) shares the remaining width.
    private IReadOnlyList<double?>? ParseTableWidths(MarkdownDirectiveNode node, int columnCount)
    {
        if (!TryGetAttribute(node.Attributes, out var value, "widths"))
        {
            return null;
        }

        var entries = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (entries.Length > columnCount)
        {
            throw CreateBindingException(
                node.LineNumber,
                $"Directive 'table' attribute 'widths' has {entries.Length} entries but the table has {columnCount} columns.");
        }

        return entries
            .Select(entry =>
            {
                if (entry == "*")
                {
                    return (double?)null;
                }

                if (!double.TryParse(entry, NumberStyles.Float, CultureInfo.InvariantCulture, out var width) ||
                    !double.IsFinite(width) || width <= 0)
                {
                    throw CreateBindingException(
                        node.LineNumber,
                        $"Directive 'table' attribute 'widths' takes widths in cm greater than 0 or '*', not '{entry}'.");
                }

                return width;
            })
            .ToList();
    }

    private bool EvaluateCondition(string conditionExpression, BindingContext context, int lineNumber)
    {
        var condition = ParseConditionExpression(conditionExpression, lineNumber);
        if (!TryResolvePath(condition.Path, context, out var resolved))
        {
            throw CreateBindingException(
                lineNumber,
                context.Record,
                $"Condition path '{condition.Path}' could not be resolved." + SuggestField(condition.Path, context));
        }

        return condition.Evaluate(resolved);
    }

    private ConditionExpression ParseConditionExpression(string expression, int lineNumber) =>
        ConditionExpression.TryParse(expression, out var condition, out var error)
            ? condition!
            : throw CreateBindingException(lineNumber, error!);

    private void ValidateConditionExpression(string conditionExpression, int lineNumber)
    {
        _ = ParseConditionExpression(conditionExpression, lineNumber);
    }

    /// <summary>
    /// Binds the placeholders of <paramref name="input"/>; adds the data path of each placeholder to
    /// <paramref name="dataPaths"/> when given.
    /// </summary>
    private string Interpolate(string input, BindingContext context, int lineNumber, List<string>? dataPaths = null)
    {
        var text = TextOf(input);
        foreach (var part in text.Parts)
        {
            if (part.Path is { } path)
            {
                dataPaths?.Add(DataPathOf(path, context.Root, context.Item));
            }
        }

        return Interpolate(text, context, lineNumber);
    }

    // Substituted values are never scanned for placeholders, so braces in data print as is.
    private string Interpolate(TemplateText text, BindingContext context, int lineNumber)
    {
        if (text.Parts is [var only])
        {
            return BindPart(only, context, lineNumber);
        }

        var values = new string[text.Parts.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = BindPart(text.Parts[i], context, lineNumber);
        }

        return string.Concat(values);
    }

    private string BindPart(TemplatePart part, BindingContext context, int lineNumber)
    {
        if (part.Path is not { } path)
        {
            return part.Literal;
        }

        var filter = part.Filter;
        var found = TryResolvePath(path, context, out var resolved);

        if (filter?.Kind == PlaceholderFilterKind.Default)
        {
            // Missing, null and "" print the default; whitespace and every other value print as is.
            var isEmpty = !found ||
                resolved.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
                (resolved.ValueKind == JsonValueKind.String && resolved.GetString()!.Length == 0);
            return isEmpty ? filter.Argument! : ConvertToString(resolved, lineNumber, context.Record, path.Text);
        }

        if (!found)
        {
            throw CreateBindingException(
                lineNumber,
                context.Record,
                $"Field '{path.Text}' could not be resolved." + SuggestField(path.Text, context));
        }

        if (filter is null || resolved.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return ConvertToString(resolved, lineNumber, context.Record, path.Text);
        }

        try
        {
            return ValueFormatter.Format(filter, resolved, path.Text, context.Culture, _asciiSpaces);
        }
        catch (FormatException ex)
        {
            throw CreateBindingException(lineNumber, context.Record, ex.Message);
        }
    }

    /// <summary>Whether <paramref name="text"/> has a placeholder (escapes don't count).</summary>
    private static bool ContainsPlaceholder(string text)
    {
        return PlaceholderPattern().Matches(text).Any(match => match.Groups["path"].Success);
    }

    private PlaceholderFilter GetFilter(string text)
    {
        // Every filter text was parsed in the constructor; parsing again is only a fallback.
        return _filters.TryGetValue(text, out var filter) ? filter : PlaceholderFilter.Parse(text);
    }

    private string ConvertToString(
        JsonElement resolved,
        int lineNumber,
        RecordReference? recordIndex,
        string sourcePath)
    {
        switch (resolved.ValueKind)
        {
            case JsonValueKind.String:
                return resolved.GetString() ?? string.Empty;
            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
                return resolved.GetRawText();
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return string.Empty;
            default:
                throw CreateBindingException(
                    lineNumber,
                    recordIndex,
                    $"Field '{sourcePath}' resolves to an unsupported value type '{resolved.ValueKind}'.");
        }
    }

    private bool TryResolvePath(string path, BindingContext context, out JsonElement resolved) =>
        TryResolvePath(PathOf(path), context, out resolved);

    private bool TryResolvePath(FieldPath path, BindingContext context, out JsonElement resolved)
    {
        // A `record.` prefix always addresses the record, also inside a table row.
        if (path.FromRecord)
        {
            if (TryResolveFromElement(context.Root, path.Segments, out resolved))
            {
                return true;
            }
        }
        else
        {
            for (var scope = context.Item; scope is not null; scope = scope.Outer)
            {
                if (TryResolveFromElement(scope.Value, path.Segments, out resolved))
                {
                    return true;
                }
            }

            if (TryResolveFromElement(context.Root, path.Segments, out resolved))
            {
                return true;
            }
        }

        // A field declared optional that is missing (or an optional object on the way that is null) binds as null.
        if (IsMissingOptional(path.Text, context))
        {
            resolved = default;
            return true;
        }

        return false;
    }

    /// <summary>
    /// The data path a placeholder's path binds from, scoped as resolving it (<c>record.</c>
    /// the record, else the row's item, then the record): the record's own JSON names, <c>.</c> for members and
    /// <c>[n]</c> for indexes, a row's item as <c>lines[2]</c>. Segments the data doesn't have are kept as written.
    /// </summary>
    private static string DataPathOf(FieldPath path, JsonElement root, ItemScope? item)
    {
        if (!path.FromRecord)
        {
            for (var scope = item; scope is not null; scope = scope.Outer)
            {
                if (TryResolveFromElement(scope.Value, path.Segments, out _))
                {
                    return DataPathFrom(scope.Value, path.Segments, scope.Path.Text);
                }
            }
        }

        return DataPathFrom(root, path.Segments, prefix: null);
    }

    private static string DataPathFrom(JsonElement source, string[] segments, string? prefix)
    {
        var result = new System.Text.StringBuilder(prefix);
        var current = (JsonElement?)source;
        foreach (var segment in segments)
        {
            var isIndex = int.TryParse(segment, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index);
            if (current is { ValueKind: JsonValueKind.Object } element && TryGetPropertyName(element, segment, out var name, out var value))
            {
                AppendMember(result, name);
                current = value;
            }
            else if (current is { ValueKind: JsonValueKind.Array } array && isIndex && index >= 0 && index < array.GetArrayLength())
            {
                result.Append('[').Append(index.ToString(CultureInfo.InvariantCulture)).Append(']');
                current = array[index];
            }
            else
            {
                current = null;
                if (isIndex)
                {
                    result.Append('[').Append(segment).Append(']');
                }
                else
                {
                    AppendMember(result, segment);
                }
            }
        }

        return result.ToString();

        static void AppendMember(System.Text.StringBuilder builder, string name)
        {
            if (builder.Length != 0)
            {
                builder.Append('.');
            }

            builder.Append(name);
        }
    }

    // As TryGetPropertyCaseInsensitive, with the property's name as the data spells it.
    private static bool TryGetPropertyName(JsonElement element, string propertyName, out string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (HasName(property, propertyName))
            {
                name = property.Name;
                value = property.Value;
                return true;
            }
        }

        name = propertyName;
        value = default;
        return false;
    }

    private static readonly JsonElement EmptyArray = ParseElement("[]");

    private static JsonElement ParseElement(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    // Whether the path stops at a field the template's data: section declares optional ('?'): missing or null in the
    // data. Only with a declaration; scopes as binding: record. the record, else the row's item, then the record.
    private bool IsMissingOptional(string path, BindingContext context)
    {
        if (_definition.Data is not { } data)
        {
            return false;
        }

        if (path.StartsWith("record.", StringComparison.OrdinalIgnoreCase))
        {
            return StopsAtOptional(context.Root, data.Fields, path["record.".Length..]);
        }

        for (var scope = context.Item; scope is not null; scope = scope.Outer)
        {
            if (scope.Fields is { } itemFields && StopsAtOptional(scope.Value, itemFields, path))
            {
                return true;
            }
        }

        return StopsAtOptional(context.Root, data.Fields, path);
    }

    // Walks the data and the declared fields together; true when the data stops (missing or null) at an optional field.
    // A miss below an 'any' value, an undeclared field or an index out of range isn't optional.
    private static bool StopsAtOptional(JsonElement source, IReadOnlyList<DataField> fields, string path)
    {
        var current = source;
        IReadOnlyList<DataField>? children = fields;
        DataField? array = null;
        foreach (var segment in path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (children is not null)
            {
                if (DataField.Find(children, segment) is not { } field || current.ValueKind != JsonValueKind.Object)
                {
                    return false;
                }

                if (!TryGetPropertyCaseInsensitive(current, segment, out var next) || next.ValueKind == JsonValueKind.Null)
                {
                    return field.Optional;
                }

                current = next;
                children = field.Kind == DataFieldKind.Object ? field.Children : null;
                array = field.Kind == DataFieldKind.Array ? field : null;
            }
            else if (array is not null &&
                current.ValueKind == JsonValueKind.Array &&
                int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
                index < current.GetArrayLength())
            {
                current = current[index];
                children = array.ItemKind == DataFieldKind.Object ? array.Children : null;
                array = null;
            }
            else
            {
                return false;
            }
        }

        return false;
    }

    // The declared fields of the items of a table's rowsFrom array (an array of objects), or null without a declaration.
    private IReadOnlyList<DataField>? DeclaredItemFields(string rowsFrom, BindingContext context)
    {
        if (_definition.Data is not { } data)
        {
            return null;
        }

        if (rowsFrom.StartsWith("record.", StringComparison.OrdinalIgnoreCase))
        {
            return ItemFields(data.Fields, rowsFrom["record.".Length..]);
        }

        for (var scope = context.Item; scope is not null; scope = scope.Outer)
        {
            if (scope.Fields is { } itemFields && ItemFields(itemFields, rowsFrom) is { } fields)
            {
                return fields;
            }
        }

        return ItemFields(data.Fields, rowsFrom);
    }

    // A numeric segment indexes an array of objects (rowsFrom=groups.0.lines).
    private static IReadOnlyList<DataField>? ItemFields(IReadOnlyList<DataField> fields, string path)
    {
        IReadOnlyList<DataField>? children = fields;
        DataField? array = null;
        foreach (var segment in path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (children is not null && DataField.Find(children, segment) is { } next)
            {
                children = next.Kind == DataFieldKind.Object ? next.Children : null;
                array = next.Kind == DataFieldKind.Array ? next : null;
            }
            else if (array is not null && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                children = array.ItemKind == DataFieldKind.Object ? array.Children : null;
                array = null;
            }
            else
            {
                return null;
            }
        }

        return array is { ItemKind: DataFieldKind.Object } ? array.Children : null;
    }

    private static bool TryResolveFromElement(
        JsonElement source,
        string[] segments,
        out JsonElement resolved)
    {
        resolved = source;

        if (segments.Length == 0)
        {
            return false;
        }

        foreach (var segment in segments)
        {
            if (resolved.ValueKind == JsonValueKind.Object)
            {
                if (!TryGetPropertyCaseInsensitive(resolved, segment, out resolved))
                {
                    return false;
                }

                continue;
            }

            if (resolved.ValueKind == JsonValueKind.Array &&
                int.TryParse(segment, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            {
                if (index < 0 || index >= resolved.GetArrayLength())
                {
                    return false;
                }

                resolved = resolved[index];
                continue;
            }

            return false;
        }

        return true;
    }

    // " Did you mean 'x'?" for a path that didn't resolve: the property names of the object where it stopped (the
    // table row first, then the record), compared with the segment that wasn't there.
    private static string SuggestField(string path, BindingContext context)
    {
        if (path.StartsWith("record.", StringComparison.OrdinalIgnoreCase))
        {
            return SuggestField(context.Root, path["record.".Length..]);
        }

        var local = context.Item is { } item ? SuggestField(item.Value, path) : string.Empty;
        return local.Length != 0 ? local : SuggestField(context.Root, path);
    }

    private static string SuggestField(JsonElement source, string path)
    {
        var current = source;
        foreach (var segment in path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (current.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            if (!TryGetPropertyCaseInsensitive(current, segment, out var next))
            {
                return NameSuggestion.DidYouMean(segment, current.EnumerateObject().Select(property => property.Name));
            }

            current = next;
        }

        return string.Empty;
    }

    private static bool TryGetPropertyCaseInsensitive(
        JsonElement element,
        string propertyName,
        out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (HasName(property, propertyName))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private void EnsureOnlyAllowedAttributes(MarkdownDirectiveNode node, IReadOnlyCollection<string> allowedAttributes)
    {
        var name = MarkdownTemplateParser.DirectiveNames.FirstOrDefault(
            candidate => candidate.Equals(node.Name, StringComparison.OrdinalIgnoreCase)) ?? node.Name;
        if (MarkdownTemplateParser.UnsupportedAttributeMessage(name, node.Attributes, allowedAttributes) is { } message)
        {
            throw CreateBindingException(node.LineNumber, message);
        }
    }

    // The levels of a :::toc: 1 to 6, by default 3.
    private int ParseTocLevels(MarkdownDirectiveNode node)
    {
        EnsureOnlyAllowedAttributes(node, MarkdownTemplateParser.DirectiveAttributes["toc"]);
        if (!TryGetAttribute(node.Attributes, out var value, "levels"))
        {
            return BookBlocks.DefaultTocLevels;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var levels) ||
            levels is < 1 or > MarkdownTemplateParser.MaxHeadingLevel)
        {
            throw CreateBindingException(
                node.LineNumber,
                $"Directive 'toc' attribute 'levels' must be a heading level from 1 to {MarkdownTemplateParser.MaxHeadingLevel}, not '{value}'.");
        }

        return levels;
    }

    private double? ParseNullableDoubleAttribute(MarkdownDirectiveNode node, params string[] names)
    {
        if (!TryGetAttribute(node.Attributes, out var value, names))
        {
            return null;
        }

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            throw CreateBindingException(node.LineNumber, $"Directive '{node.Name}' attribute '{names[0]}' takes a number, not '{value}'.");
        }

        return number;
    }

    private bool? ParseNullableBooleanAttribute(MarkdownDirectiveNode node, params string[] names)
    {
        if (!TryGetAttribute(node.Attributes, out var value, names))
        {
            return null;
        }

        if (!bool.TryParse(value, out var parsed))
        {
            var label = string.Join("/", names);
            throw CreateBindingException(node.LineNumber, $"Directive '{node.Name}' attribute '{label}' must be true or false.");
        }

        return parsed;
    }

    private static string? ParseNullableStringAttribute(MarkdownDirectiveNode node, params string[] names)
    {
        return TryGetAttribute(node.Attributes, out var value, names) ? value : null;
    }

    private static bool TryGetAttribute(
        IReadOnlyDictionary<string, string> attributes,
        out string value,
        params string[] names)
    {
        foreach (var name in names)
        {
            if (attributes.TryGetValue(name, out var resolved))
            {
                value = resolved ?? string.Empty;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    private DocumentTemplateException CreateBindingException(int lineNumber, string message)
    {
        return MarkdownTemplateParser.CreateParseException(_templateName, lineNumber, message);
    }

    private DocumentTemplateException CreateBindingException(int lineNumber, RecordReference? record, string message)
    {
        var templateLabel = string.IsNullOrWhiteSpace(_templateName) ? "template" : $"'{_templateName}'";
        var recordText = record.HasValue ? $" for record {record.Value}" : string.Empty;
        return new DocumentTemplateException(
            $"Markdown template binding failed in {templateLabel} at line {lineNumber}{recordText}: {message}",
            _templateName,
            lineNumber,
            record?.ToString());
    }

    // An escaped backslash (\\ in a run of backslashes directly before {{ or }}, written as one \), an escaped brace
    // pair (\{{ or \}}, written as {{ or }}), or {{ path }} or {{ path | filter:argument }}; quoted filter arguments
    // may contain '}'. Runs are read left to right: \\{{ name }} is a backslash and a placeholder, \\\{{ a backslash
    // and literal braces. Backslashes anywhere else are plain text.
    [GeneratedRegex(
        @"(?<backslash>\\\\(?=\\*(?:\{\{|\}\})))|(?<escape>\\\{\{|\\\}\})|\{\{\s*(?<path>[A-Za-z0-9_.-]+)\s*(?:\|(?<filter>(?:[^}""']|""[^""]*""|'[^']*')*))?\}\}",
        RegexOptions.CultureInvariant)]
    internal static partial Regex PlaceholderPattern();

    // Item: the innermost item being bound (a table row of rowsFrom, a :::each item), with its enclosing items.
    private readonly record struct BindingContext(
        JsonElement Root,
        ItemScope? Item,
        RecordReference Record,
        CultureInfo Culture)
    {
        public BindingContext Enter(JsonElement value, IReadOnlyList<DataField>? fields, DeferredPath path) =>
            this with { Item = new ItemScope(value, fields, path, Item) };
    }

    // An item paths resolve in before the record: its value, its declared fields (with a data: section, to bind its
    // optional fields as null), its data path (lines[2]) and the item it is inside of.
    private sealed record ItemScope(JsonElement Value, IReadOnlyList<DataField>? Fields, DeferredPath Path, ItemScope? Outer);

    private readonly record struct ParagraphDirectiveOptions(
        double? LeftCm,
        double? TopCm,
        double? WidthCm,
        double? HeightCm,
        bool? Border,
        double? PaddingCm,
        DocumentStyleSpec? Look,
        string? Pages,
        bool? KeepTogether,
        bool? KeepWithNext);

    private readonly record struct ImageDirectiveOptions(
        string Path,
        double? LeftCm,
        double? TopCm,
        double? WidthCm,
        double? HeightCm,
        bool? KeepAspectRatio,
        DocumentStyleSpec? Look,
        string? Alt,
        TemplateLink? Link,
        string? Pages,
        bool? KeepWithNext,
        string? Float);

    private readonly record struct SpacerDirectiveOptions(double SpacingCm);

    private readonly record struct TableDirectiveOptions(
        string? RowsFrom,
        bool? Zebra,
        bool? HeaderRow,
        string? Borders,
        IReadOnlyList<double?>? Widths,
        bool? SplitRows,
        bool? KeepTogether,
        bool? KeepWithNext);
}

/// <summary>A record in error messages: its 1-based position, or the caller's identifier when there is one.</summary>
internal readonly record struct RecordReference(int Index, string? Id)
{
    public override string ToString()
    {
        return Id is null ? (Index + 1).ToString(CultureInfo.InvariantCulture) : $"'{Id}'";
    }
}

/// <summary>A bound record: the document specification and, per block, the template line it comes from.</summary>
/// <summary>
/// A block built from the template alone: its attributes, a label for messages, its line and, for a table, the line
/// of every column.
/// </summary>
internal sealed partial record TemplateBlock(DocumentBlockSpec Block, string Label, int Line, IReadOnlyList<int> ColumnLines)
{
    /// <summary>The line an error about this block applies to: the column's line for a column error.</summary>
    public int LineOf(string message)
    {
        var match = ColumnReference().Match(message);
        return match.Success && int.TryParse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture, out var column) &&
            column < ColumnLines.Count
            ? ColumnLines[column]
            : Line;
    }

    [GeneratedRegex(@"\.columns\[(\d+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnReference();
}

internal sealed record BoundDocument(DocumentTemplateSpec Spec, IReadOnlyList<int> BlockLines)
{
    /// <summary>The images read when the record was checked, set by <see cref="DocumentTemplate"/>.</summary>
    public ImageStore Images { get; init; } = null!;
}
