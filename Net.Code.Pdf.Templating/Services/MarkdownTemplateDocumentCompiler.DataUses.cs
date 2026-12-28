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

    /// <summary>The <c>from</c> of a <c>:::each</c>.</summary>
    Each,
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

        CollectNodeUses(_definition.Nodes, conditional: false, scope: null, uses);
        return uses;
    }

    private void CollectNodeUses(IReadOnlyList<MarkdownTemplateNode> nodes, bool conditional, DataUse? scope, List<DataUse> uses)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case MarkdownParagraphNode paragraphNode:
                    CollectSpanUses(paragraphNode.Spans, conditional, rows: scope, uses);
                    break;
                case MarkdownHeadingNode headingNode:
                    CollectSpanUses(headingNode.Spans, conditional, rows: scope, uses);
                    break;
                case MarkdownCodeNode codeNode:
                    CollectSpanUses(codeNode.Spans, conditional, rows: scope, uses);
                    break;
                case MarkdownDirectiveNode directiveNode:
                    CollectDirectiveUses(directiveNode, conditional, scope, uses);
                    break;
                case MarkdownIfNode ifNode:
                    {
                        var path = ParseConditionExpression(ifNode.Condition, ifNode.LineNumber).Path;
                        uses.Add(new DataUse(path, DataUseKind.Condition, null, null, ifNode.LineNumber, conditional, scope));
                        CollectNodeUses(ifNode.Children, conditional: true, scope, uses);
                        break;
                    }
                case MarkdownEachNode eachNode:
                    {
                        // The blocks repeat for each item; inside, paths resolve in the item first (as a table row's do).
                        var each = new DataUse(eachNode.From, DataUseKind.Each, null, null, eachNode.LineNumber, conditional, scope);
                        uses.Add(each);
                        CollectNodeUses(eachNode.Children, conditional, each, uses);
                        break;
                    }
                case MarkdownWrapperNode groupNode:
                    CollectNodeUses(groupNode.Children, conditional, scope, uses);
                    break;
                case MarkdownImageNode imageNode:
                    CollectPlaceholderUses(imageNode.Path, imageNode.LineNumber, conditional, rows: scope, uses, imagePath: true);
                    CollectPlaceholderUses(imageNode.Alt, imageNode.LineNumber, conditional, rows: scope, uses);
                    CollectLinkUses(imageNode.Link, conditional, rows: scope, uses);
                    CollectSpanUses(imageNode.Caption, conditional, rows: scope, uses);
                    break;
                case MarkdownTableNode tableNode:
                    CollectTableUses(tableNode, conditional, scope, rowsFrom: null, uses);
                    break;
                case MarkdownQuoteNode quoteNode:
                    CollectNodeUses(quoteNode.Children, conditional, scope, uses);
                    break;
                case MarkdownListNode listNode:
                    foreach (var item in listNode.Items)
                    {
                        CollectNodeUses(item.Children, conditional, scope, uses);
                    }

                    break;
            }
        }
    }

    private void CollectDirectiveUses(MarkdownDirectiveNode node, bool conditional, DataUse? scope, List<DataUse> uses)
    {
        if (node.Spans is { } spans)
        {
            CollectSpanUses(spans, conditional, rows: scope, uses);
        }

        if (node.Name.Equals("image", StringComparison.OrdinalIgnoreCase))
        {
            var image = ParseImageDirectiveOptions(node);
            CollectPlaceholderUses(image.Path, node.LineNumber, conditional, rows: scope, uses, imagePath: true);
            if (image.Alt is { } alt)
            {
                CollectPlaceholderUses(alt, node.LineNumber, conditional, rows: scope, uses);
            }

            CollectLinkUses(image.Link, conditional, rows: scope, uses);
        }
        else if (node.Table is { } table)
        {
            var rowsFrom = ParseTableDirectiveOptions(node).RowsFrom is { } path
                ? new DataUse(path, DataUseKind.RowsFrom, null, null, node.LineNumber, conditional, scope)
                : null;
            if (rowsFrom is not null)
            {
                uses.Add(rowsFrom);
            }

            CollectTableUses(table, conditional, scope, rowsFrom, uses);
        }
    }

    // The header binds in the enclosing scope; with rowsFrom, the body row binds against each item first.
    private static void CollectTableUses(MarkdownTableNode table, bool conditional, DataUse? scope, DataUse? rowsFrom, List<DataUse> uses)
    {
        foreach (var column in table.Columns)
        {
            CollectSpanUses(column.Header, conditional, rows: scope, uses);
        }

        foreach (var cell in table.Rows.SelectMany(row => row.Cells))
        {
            CollectSpanUses(cell, conditional, rowsFrom ?? scope, uses);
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
                CollectLinkUses(link, conditional, rows, uses);
            }
        }
    }

    private static void CollectLinkUses(TemplateLink? link, bool conditional, DataUse? rows, List<DataUse> uses)
    {
        foreach (var (isPlaceholder, text) in link?.Destination ?? [])
        {
            if (isPlaceholder)
            {
                CollectPlaceholderUses(text, link!.LineNumber, conditional, rows, uses);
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
