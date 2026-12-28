using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Builds the logical structure of a tagged PDF: the elements of blocks inside those of their block quotes and list items,
/// each created when first needed.
/// </summary>
internal sealed class StructureBuilder
{
    // The elements of block quotes and list items, the list element of each list, and the body of each list item.
    private readonly Dictionary<LayoutContainer, StructureNode> _containerNodes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, StructureNode> _listNodes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<StructureNode, StructureNode> _itemBodies = new(ReferenceEqualityComparer.Instance);

    public DocumentStructure Document { get; } = new();

    /// <summary>Lets a container that is placed again (a note's copy) get an element of its own.</summary>
    public void Forget(LayoutContainer container) => _containerNodes.Remove(container);

    /// <summary>
    /// The structure element of a block's content: a heading by level, a paragraph, code, a table (its rows and
    /// cells are added as they are placed) or a figure with alternative text, inside the elements of its block
    /// quotes and list items. Null for what has no content (a divider, a spacer) and for a decorative image.
    /// The figure of an image with a link is in a link element, and without alternative text its destination describes it.
    /// </summary>
    public StructureNode? StructureOf(LayoutBlock block)
    {
        var role = block switch
        {
            TextBlock { KeepTogether: true } heading => StructureNode.Heading(heading.HeadingLevel),
            TextBlock => StructureRole.P,
            CodeBlock => StructureRole.Code,
            TableBlock => StructureRole.Table,
            TocBlock => StructureRole.TOC,
            ImageBlock image when !string.IsNullOrWhiteSpace(image.Alt) || image.Link is not null => StructureRole.Figure,
            _ => (StructureRole?)null
        };

        if (role is not { } known)
        {
            return null;
        }

        var parent = ContainerParent(block.Containers, block.Containers.Count);
        if (block is not ImageBlock figure)
        {
            return new StructureNode(known, parent);
        }

        return new StructureNode(known, figure.Link is null ? parent : new StructureNode(StructureRole.Link, parent))
        {
            Alt = string.IsNullOrWhiteSpace(figure.Alt) ? figure.Link : figure.Alt.Trim()
        };
    }

    /// <summary>
    /// The element inside the first <paramref name="count"/> containers: the document, a block quote, or the body
    /// of a list item; the elements are created when first needed.
    /// </summary>
    public StructureNode ContainerParent(IReadOnlyList<LayoutContainer> containers, int count)
    {
        var parent = Document.Root;
        for (var index = 0; index < count; index++)
        {
            if (containers[index].Kind == DocumentContainerKind.Column)
            {
                continue;
            }

            var node = ContainerNode(containers[index], parent);
            if (containers[index].Kind == DocumentContainerKind.ListItem)
            {
                if (!_itemBodies.TryGetValue(node, out var body))
                {
                    body = new StructureNode(StructureRole.LBody, node);
                    _itemBodies[node] = body;
                }

                node = body;
            }

            parent = node;
        }

        return parent;
    }

    // A block quote's element, or a list item's (in its list's element, created with the first item).
    public StructureNode ContainerNode(LayoutContainer container, StructureNode parent)
    {
        if (_containerNodes.TryGetValue(container, out var node))
        {
            return node;
        }

        if (container.Kind == DocumentContainerKind.Quote)
        {
            node = new StructureNode(StructureRole.BlockQuote, parent);
        }
        else
        {
            var key = container.List ?? container;
            if (!_listNodes.TryGetValue(key, out var list))
            {
                list = new StructureNode(StructureRole.L, parent);
                _listNodes[key] = list;
            }

            node = new StructureNode(StructureRole.LI, list);
        }

        _containerNodes[container] = node;
        return node;
    }
}
