namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The role of a structure element: the standard structure types of tagged PDF that the template's blocks map to.
/// Layout knows them without knowing PDF; the PDF painter writes them as a structure tree when tagging is on.
/// </summary>
internal enum StructureRole
{
    Document,
    H1,
    H2,
    H3,
    H4,
    H5,
    H6,
    P,
    L,
    LI,
    Lbl,
    LBody,
    BlockQuote,
    Code,
    Table,
    THead,
    TBody,
    TR,
    TH,
    TD,
    Figure,
    Link,
    TOC,
    TOCI
}

/// <summary>
/// One element of the logical structure: its role, its parent and its kids in reading order. A kid is a child element
/// or an item the element's content was placed with (a text run, an image, a link's clickable area). Built by the
/// layout engine in template order, then only read.
/// </summary>
internal sealed class StructureNode
{
    // Null, the only kid, or a list of them: most elements (a table's cells) have one.
    private object? _kids;

    public StructureNode(StructureRole role, StructureNode? parent)
        : this(role, parent, first: false)
    {
    }

    private StructureNode(StructureRole role, StructureNode? parent, bool first)
    {
        Role = role;
        Parent = parent;
        parent?.Add(this, first);
    }

    public StructureRole Role { get; }

    public StructureNode? Parent { get; }

    /// <summary>The kids in reading order: <see cref="StructureNode"/>s and <see cref="LaidOutItem"/>s.</summary>
    public IReadOnlyList<object> Kids => _kids switch
    {
        null => [],
        List<object> list => list,
        var only => [only]
    };

    /// <summary>The alternative text of a figure, or the description of a link.</summary>
    public string? Alt { get; init; }

    /// <summary>The heading role of a level (1 to 6; other levels are clamped).</summary>
    public static StructureRole Heading(int level) => Math.Clamp(level, 1, 6) switch
    {
        1 => StructureRole.H1,
        2 => StructureRole.H2,
        3 => StructureRole.H3,
        4 => StructureRole.H4,
        5 => StructureRole.H5,
        _ => StructureRole.H6
    };

    /// <summary>Creates a child that comes before every other kid (a list item's label, placed after its body).</summary>
    public StructureNode AddFirst(StructureRole role) => new(role, this, first: true);

    internal void Add(LaidOutItem item) => Add(item, first: false);

    private void Add(object kid, bool first)
    {
        if (_kids is null)
        {
            _kids = kid;
            return;
        }

        if (_kids is not List<object> list)
        {
            _kids = list = [_kids];
        }

        list.Insert(first ? 0 : list.Count, kid);
    }
}

/// <summary>
/// The logical structure of a laid-out document: a <see cref="StructureRole.Document"/> root with one element per block
/// in template order, and the element each content item belongs to. Items without an element (header and footer,
/// page numbers, borders, fills, rules, dividers, repeated table headers, images without alternative text) are page
/// furniture: artifacts in a tagged PDF.
/// </summary>
internal sealed class DocumentStructure
{
    public StructureNode Root { get; } = new(StructureRole.Document, null);

    /// <summary>The element <paramref name="item"/> belongs to, or <see langword="null"/> for page furniture.</summary>
    public StructureNode? NodeOf(LaidOutItem item) => item.Element;

    internal void Add(LaidOutItem item, StructureNode node)
    {
        item.Element = node;
        node.Add(item);
    }
}
