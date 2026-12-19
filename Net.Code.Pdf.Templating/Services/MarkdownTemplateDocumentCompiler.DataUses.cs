using System.Text.RegularExpressions;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>How a template uses a data path.</summary>
internal enum DataUseKind
{
    /// <summary>A placeholder (in text, a link destination, an image path or the document title).</summary>
    Placeholder,

    /// <summary>The path of a <c>:::if</c> condition.</summary>
    Condition,

    /// <summary>The <c>rowsFrom</c> of a data-driven table.</summary>
    RowsFrom,
}

/// <summary>
/// One use of a data path in the template, at <paramref name="Line"/>. <paramref name="Rows"/> is the
/// <c>rowsFrom</c> use whose item the path resolves against first (it is in the table's repeated row), or
/// <see langword="null"/> for the record. <paramref name="Conditional"/>: the use is inside a <c>:::if</c>.
/// <paramref name="ImagePath"/>: a placeholder in an image's path, not in text.
/// </summary>
internal sealed record DataUse(
    string Path,
    DataUseKind Kind,
    PlaceholderFilterKind? Filter,
    string? FilterName,
    int Line,
    bool Conditional,
    DataUse? Rows,
    bool ImagePath = false);

internal sealed partial class MarkdownTemplateDocumentCompiler
{
    /// <summary>
    /// Every data path the template uses, in template order: placeholders, link destinations, image paths,
    /// <c>:::if</c> conditions and <c>rowsFrom</c>, each with the scope it binds in. Call after the constructor's
    /// validation, which parsed every directive and filter.
    /// </summary>
    internal IReadOnlyList<DataUse> DataUses()
    {
        var uses = new List<DataUse>();
        if (!string.IsNullOrWhiteSpace(_definition.DocumentTitleTemplate))
        {
            CollectPlaceholderUses(_definition.DocumentTitleTemplate, _definition.DocumentTitleLine, conditional: false, rows: null, uses);
        }

        CollectNodeUses(_definition.Nodes, conditional: false, uses);
        return uses;
    }

    private void CollectNodeUses(IReadOnlyList<MarkdownTemplateNode> nodes, bool conditional, List<DataUse> uses)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case MarkdownParagraphNode paragraphNode:
                    CollectSpanUses(paragraphNode.Spans, conditional, rows: null, uses);
                    break;
                case MarkdownHeadingNode headingNode:
                    CollectSpanUses(headingNode.Spans, conditional, rows: null, uses);
                    break;
                case MarkdownCodeNode codeNode:
                    CollectSpanUses(codeNode.Spans, conditional, rows: null, uses);
                    break;
                case MarkdownDirectiveNode directiveNode:
                    CollectDirectiveUses(directiveNode, conditional, uses);
                    break;
                case MarkdownIfNode ifNode:
                {
                    var (path, _) = ParseConditionExpression(ifNode.Condition, ifNode.LineNumber);
                    uses.Add(new DataUse(path, DataUseKind.Condition, null, null, ifNode.LineNumber, conditional, null));
                    CollectNodeUses(ifNode.Children, conditional: true, uses);
                    break;
                }
                case MarkdownImageNode imageNode:
                    CollectPlaceholderUses(imageNode.Path, imageNode.LineNumber, conditional, rows: null, uses, imagePath: true);
                    CollectPlaceholderUses(imageNode.Alt, imageNode.LineNumber, conditional, rows: null, uses);
                    break;
                case MarkdownTableNode tableNode:
                    CollectTableUses(tableNode, conditional, rowsFrom: null, uses);
                    break;
                case MarkdownQuoteNode quoteNode:
                    CollectNodeUses(quoteNode.Children, conditional, uses);
                    break;
                case MarkdownListNode listNode:
                    foreach (var item in listNode.Items)
                    {
                        CollectNodeUses(item.Children, conditional, uses);
                    }

                    break;
            }
        }
    }

    private void CollectDirectiveUses(MarkdownDirectiveNode node, bool conditional, List<DataUse> uses)
    {
        if (node.Spans is { } spans)
        {
            CollectSpanUses(spans, conditional, rows: null, uses);
        }
        else if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            var image = ParseImageDirectiveOptions(node);
            CollectPlaceholderUses(image.Path, node.LineNumber, conditional, rows: null, uses, imagePath: true);
            if (image.Alt is { } alt)
            {
                CollectPlaceholderUses(alt, node.LineNumber, conditional, rows: null, uses);
            }
        }
        else if (node.Table is { } table)
        {
            var rowsFrom = ParseTableDirectiveOptions(node).RowsFrom is { } path
                ? new DataUse(path, DataUseKind.RowsFrom, null, null, node.LineNumber, conditional, null)
                : null;
            if (rowsFrom is not null)
            {
                uses.Add(rowsFrom);
            }

            CollectTableUses(table, conditional, rowsFrom, uses);
        }
    }

    // The header binds against the record; with rowsFrom, the body row binds against each item first.
    private static void CollectTableUses(MarkdownTableNode table, bool conditional, DataUse? rowsFrom, List<DataUse> uses)
    {
        foreach (var column in table.Columns)
        {
            CollectSpanUses(column.Header, conditional, rows: null, uses);
        }

        foreach (var cell in table.Rows.SelectMany(row => row.Cells))
        {
            CollectSpanUses(cell, conditional, rowsFrom, uses);
        }
    }

    private static void CollectSpanUses(IReadOnlyList<TemplateSpan> spans, bool conditional, DataUse? rows, List<DataUse> uses)
    {
        var links = new HashSet<TemplateLink>(ReferenceEqualityComparer.Instance);
        foreach (var span in spans)
        {
            if (span.Kind == TemplateSpanKind.Placeholder)
            {
                CollectPlaceholderUses(span.Text, span.LineNumber, conditional, rows, uses);
            }

            if (span.Link is { } link && links.Add(link))
            {
                foreach (var (isPlaceholder, text) in link.Destination)
                {
                    if (isPlaceholder)
                    {
                        CollectPlaceholderUses(text, link.LineNumber, conditional, rows, uses);
                    }
                }
            }
        }
    }

    private static void CollectPlaceholderUses(string text, int line, bool conditional, DataUse? rows, List<DataUse> uses, bool imagePath = false)
    {
        foreach (Match match in PlaceholderPattern().Matches(text))
        {
            if (!match.Groups["path"].Success)
            {
                continue;
            }

            var filter = match.Groups["filter"].Success ? PlaceholderFilter.Parse(match.Groups["filter"].Value) : null;
            uses.Add(new DataUse(
                match.Groups["path"].Value,
                DataUseKind.Placeholder,
                filter?.Kind,
                filter?.Name,
                line,
                conditional,
                rows,
                imagePath));
        }
    }
}
