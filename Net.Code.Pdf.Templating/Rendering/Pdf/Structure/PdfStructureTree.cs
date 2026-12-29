using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Rendering.Pdf.Structure;

/// <summary>
/// Writes the logical structure of a laid-out document as a tagged PDF structure tree (ISO 32000-1, 14.7 and 14.8):
/// while the pages are painted it numbers each marked-content sequence of a structure element on its page
/// (<c>MCID</c>) and gives each link annotation a key in the parent tree; after the pages it writes the elements in
/// reading order (the template's), each with its marked-content references (<c>MCR</c>) and annotation references
/// (<c>OBJR</c>), the parent tree, and the structure tree root. An element spanning pages has a reference per page.
/// Objects are numbered in first-use order, so the output stays byte-deterministic.
/// </summary>
internal sealed class PdfStructureTree(PdfWriter writer, DocumentStructure structure, int pageCount)
{
    private readonly Dictionary<StructureNode, PdfReference> _references = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LaidOutItem, (PdfReference Page, int Id)> _marks = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LinkItem, (PdfReference Page, PdfReference Annotation)> _annotations = new(ReferenceEqualityComparer.Instance);
    private readonly List<PdfArray> _pageParents = [];
    private readonly List<StructureNode> _annotationParents = [];

    /// <summary>The structure element of an item, or <see langword="null"/> for page furniture (an artifact).</summary>
    public StructureNode? NodeOf(LaidOutItem item) => structure.NodeOf(item);

    /// <summary>Starts the next page; returns its key in the parent tree (<c>/StructParents</c>).</summary>
    public int BeginPage()
    {
        _pageParents.Add(new PdfArray());
        return _pageParents.Count - 1;
    }

    /// <summary>Starts a marked-content sequence of <paramref name="node"/> with <paramref name="item"/>; returns its MCID.</summary>
    public int Mark(StructureNode node, LaidOutItem item, PdfReference page)
    {
        var parents = _pageParents[^1];
        var id = parents.Count;
        parents.Add(ReferenceOf(node));
        _marks[item] = (page, id);
        return id;
    }

    /// <summary>Adds <paramref name="item"/> to the sequence <paramref name="previous"/> started.</summary>
    public void Continue(LaidOutItem item, LaidOutItem previous) => _marks[item] = _marks[previous];

    /// <summary>
    /// The parent tree key of a link annotation (<c>/StructParent</c>), or <see langword="null"/> when its link isn't
    /// in the structure.
    /// </summary>
    public int? AnnotationKey(LinkItem link)
    {
        if (NodeOf(link) is not { } node)
        {
            return null;
        }

        _annotationParents.Add(node);
        return pageCount + _annotationParents.Count - 1;
    }

    /// <summary>Records the annotation written for <paramref name="link"/>, for its element's <c>OBJR</c>.</summary>
    public void AddAnnotation(LinkItem link, PdfReference page, PdfReference annotation) => _annotations[link] = (page, annotation);

    /// <summary>The text of a link element (also when only its copies show it), or its figure's alternative text, as the description (<c>/Contents</c>) of its annotations.</summary>
    public string? DescriptionOf(LinkItem link)
    {
        if (NodeOf(link) is not { } node)
        {
            return null;
        }

        var text = (node.Alt ?? string.Concat(node.Kids.OfType<TextRun>().Select(run => run.Text))).Trim();
        if (text.Length == 0 && node.Kids.OfType<StructureNode>().FirstOrDefault(kid => kid.Role == StructureRole.Figure) is { Alt: { } alt })
        {
            text = alt;
        }

        return text.Length == 0 ? link.Uri : text;
    }

    /// <summary>Writes the elements, the parent tree and the root after the last page; returns the root.</summary>
    public PdfReference Write()
    {
        var root = writer.Allocate();
        var document = structure.Root;
        WriteElement(document, root);

        var numbers = new PdfArray();
        for (var page = 0; page < _pageParents.Count; page++)
        {
            numbers.Add(page);
            numbers.Add(_pageParents[page]);
        }

        for (var index = 0; index < _annotationParents.Count; index++)
        {
            numbers.Add(pageCount + index);
            numbers.Add(ReferenceOf(_annotationParents[index]));
        }

        var parentTree = writer.Add(new PdfDictionary { ["Nums"] = numbers });
        writer.Write(root, new PdfDictionary
        {
            ["Type"] = PdfName.Of("StructTreeRoot"),
            ["K"] = ReferenceOf(document),
            ["ParentTree"] = parentTree,
            ["ParentTreeNextKey"] = pageCount + _annotationParents.Count,
        });
        return root;
    }

    // An element, then its child elements, depth first: the order of the template.
    private void WriteElement(StructureNode node, PdfReference parent)
    {
        var kids = new PdfArray();
        var children = new List<StructureNode>();
        var marked = new HashSet<(PdfReference, int)>();
        foreach (var kid in node.Kids)
        {
            switch (kid)
            {
                case StructureNode child:
                    kids.Add(ReferenceOf(child));
                    children.Add(child);
                    break;
                case LinkItem link when _annotations.TryGetValue(link, out var annotation):
                    kids.Add(new PdfDictionary
                    {
                        ["Type"] = PdfName.Of("OBJR"),
                        ["Pg"] = annotation.Page,
                        ["Obj"] = annotation.Annotation,
                    });
                    break;
                case LaidOutItem item when _marks.TryGetValue(item, out var mark) && marked.Add(mark):
                    kids.Add(new PdfDictionary
                    {
                        ["Type"] = PdfName.Of("MCR"),
                        ["Pg"] = mark.Page,
                        ["MCID"] = mark.Id,
                    });
                    break;
            }
        }

        var element = new PdfDictionary
        {
            ["Type"] = PdfName.Of("StructElem"),
            ["S"] = PdfName.Of(node.Role.ToString()),
            ["P"] = parent,
        };
        if (kids.Count != 0)
        {
            element["K"] = kids;
        }

        if (node.Role == StructureRole.Figure && node.Alt is { } alt)
        {
            element["Alt"] = PdfString.FromText(PdfString.TruncateText(alt));
        }

        if (node.Role == StructureRole.TH)
        {
            element["A"] = new PdfDictionary { ["O"] = PdfName.Of("Table"), ["Scope"] = PdfName.Of("Column") };
        }

        var reference = ReferenceOf(node);
        writer.Write(reference, element);
        foreach (var child in children)
        {
            WriteElement(child, reference);
        }
    }

    private PdfReference ReferenceOf(StructureNode node)
    {
        if (!_references.TryGetValue(node, out var reference))
        {
            reference = writer.Allocate();
            _references[node] = reference;
        }

        return reference;
    }
}
