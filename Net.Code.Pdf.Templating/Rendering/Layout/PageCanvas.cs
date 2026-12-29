using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The pages as they are filled: every item placed on them, with the block parts and events of the layout report, the
/// structure element an item belongs to, and the destinations. Where things go is decided elsewhere.
/// </summary>
/// <param name="structure">The document's structure, which gets the items of its elements.</param>
/// <param name="mirrorShift">Facing pages: how far flow content and bands of an even page move right; 0 without.</param>
internal sealed class PageCanvas(DocumentStructure structure, double mirrorShift)
{
    private readonly List<List<LaidOutItem>> _pages = [];

    // For the layout report: every page's block parts and the events.
    private readonly List<List<PartBuilder>> _parts = [];
    private readonly List<LayoutEvent> _events = [];
    private PartBuilder? _part;

    // The destinations placed so far, in order, and their ids (the first place of an id wins).
    private readonly List<LayoutAnchor> _anchors = [];
    private readonly HashSet<string> _anchorIds = new(StringComparer.Ordinal);

    // The links of the content being placed when it is on several pages, whether this is a copy, and its next clickable area.
    private RepeatedLinks? _links;
    private bool _isCopy;
    private int _nextArea;

    /// <summary>What is being placed, for the report.</summary>
    public Origin Origin { get; private set; } = Origin.None;

    /// <summary>The structure element items go to; null for page furniture.</summary>
    public StructureNode? Node { get; set; }

    /// <summary>The link the last placed line ended in: a link that wraps stays one element.</summary>
    public (StructureNode Node, string Uri)? OpenLink { get; set; }

    /// <summary>Whether what is being placed is positioned in page coordinates: facing pages never move it.</summary>
    public bool Absolute { get; set; }

    /// <summary>The page index whose furniture is being placed once all pages are there; null while the pages are filled.</summary>
    public int? BandPage { get; set; }

    /// <summary>Where a link to an id goes instead: a reference to a note, to the copy on its page.</summary>
    public Dictionary<string, string> LinkTargets { get; } = new(StringComparer.Ordinal);

    public int PageCount => _pages.Count;

    public IReadOnlyList<LayoutAnchor> Anchors => _anchors;

    public IReadOnlyList<LayoutEvent> Events => _events;

    public void AddPage()
    {
        _pages.Add([]);
        _parts.Add([]);
    }

    /// <summary>The items on page index <paramref name="page"/> so far.</summary>
    public IReadOnlyList<LaidOutItem> ItemsOn(int page) => _pages[page];

    /// <summary>
    /// Puts furniture between the items of page index <paramref name="page"/>, outside the report's parts and the structure.
    /// </summary>
    public void Insert(int page, int index, IEnumerable<LaidOutItem> items) =>
        _pages[page].InsertRange(index, items.Select(item => Mirrored(item, page)));

    /// <summary>A destination that may repeat an id's place: a copy of a note.</summary>
    public void AddCopyAnchor(LayoutAnchor anchor) => _anchors.Add(anchor);

    /// <summary>Goes on in a part placed before, instead of a new one.</summary>
    public void Continue(PartBuilder part) => _part = part;

    /// <summary>The finished page of an index. A part that placed nothing (a table without header over no rows) isn't a block on it.</summary>
    public LaidOutPage Build(int page) => new(page + 1, _pages[page])
    {
        Blocks = _parts[page].Where(part => part.Placed).Select(part => part.Build()).ToArray()
    };

    // The page items go to: the current page, or the page whose bands are placed.
    public int CurrentPage => BandPage ?? (_pages.Count - 1);

    // Starts placing something new: later items and boxes go to a new part.
    public void Begin(Origin origin)
    {
        Origin = origin;
        _part = null;
    }

    // The part of what is being placed on the current page; null for what the report doesn't list (a spacer).
    public PartBuilder? Part()
    {
        if (Origin.Kind is not { } kind)
        {
            return null;
        }

        var page = CurrentPage;
        if (_part is null || _part.Page != page)
        {
            _part = new PartBuilder(kind, Origin.Line, Origin.DataPaths, Origin.Row, page);
            _parts[page].Add(_part);
        }

        return _part;
    }

    // Places an item on the current page, in the part of what is being placed.
    public void Emit(LaidOutItem item)
    {
        item = Mirrored(item, CurrentPage);
        if (item.Line != Origin.Line)
        {
            item = item with { Line = Origin.Line };
        }

        _pages[CurrentPage].Add(item);
        Part()?.Items.Add(item);

        // Lines and rectangles (borders, fills, rules, dividers) are always page furniture.
        if (item is not (TextRun or ImageItem or LinkItem))
        {
            return;
        }

        if (_isCopy)
        {
            AddCopy(item);
        }
        else if (Node is not null)
        {
            structure.Add(item, Node);
            if (item is LinkItem)
            {
                _links?.Elements.Add(Node);
            }
        }
    }

    /// <summary>Places content that comes back on later pages, and remembers its link elements for the copies.</summary>
    public void PlaceOriginal(RepeatedLinks links, Action place)
    {
        _links = links;
        place();
        _links = null;
    }

    /// <summary>Places a copy: page furniture, except that its clickable areas go to the link elements of the original.</summary>
    public void PlaceCopy(RepeatedLinks links, Action place)
    {
        var node = Node;
        (_links, _isCopy, _nextArea) = (links, true, 0);
        Node = links.Elements.Count == 0 ? links.Content : null;
        OpenLink = null;
        place();
        (_links, _isCopy) = (null, false);
        Node = node;
        OpenLink = null;
    }

    // Without an original the first copy has the block's element as its node: its link elements are made and remembered
    // here, and described by the text that isn't in the structure.
    private void AddCopy(LaidOutItem item)
    {
        if (item is LinkItem)
        {
            if (Node is not null)
            {
                _links!.Elements.Add(Node);
            }

            if (_nextArea < _links!.Elements.Count)
            {
                structure.Add(item, _links.Elements[_nextArea++]);
            }
        }
        else if (item is TextRun run && Node is { Role: StructureRole.Link } link)
        {
            link.Alt += run.Text;
        }
    }

    // Places an image and, over all of it, the clickable area of its link, which is in the link element around the figure.
    public void PlaceImage(ImageBlock block, double x, double top, double width, double height)
    {
        Emit(new ImageItem(block.ImagePath, x, top, width, height));
        if (block.Link is not { } link)
        {
            return;
        }

        var figure = Node;
        Node = figure?.Parent;
        Emit(new LinkItem(link, x, top, width, height));
        Node = figure;
    }

    // Extends the box of the current part.
    public void Extend(double x, double y, double width, double height) => Part()?.Extend(x + ShiftOf(CurrentPage), y, width, height);

    // Facing pages: how far flow content on page index <paramref name="page"/> moves right; positioned content stays.
    public double ShiftOf(int page) => Absolute || page % 2 == 0 ? 0 : mirrorShift;

    public LaidOutItem Mirrored(LaidOutItem item, int page)
    {
        var shift = ShiftOf(page);
        return shift == 0 ? item : item switch
        {
            TextRun run => run with { X = run.X + shift },
            ImageItem image => image with { X = image.X + shift },
            LinkItem link => link with { X = link.X + shift },
            LineItem line => line with { X1 = line.X1 + shift, X2 = line.X2 + shift },
            RectangleItem rectangle => rectangle with { X = rectangle.X + shift },
            _ => item,
        };
    }

    // A destination on the current page; an id placed before keeps its first place.
    public void AddAnchor(string? id, double x, double top)
    {
        if (id is not null && BandPage is null && _anchorIds.Add(id))
        {
            _anchors.Add(new LayoutAnchor(id, CurrentPage + 1, x + ShiftOf(CurrentPage), top));
        }
    }

    // An event of the layout report, its box moved as the content it points at.
    public void AddEvent(LayoutEvent layoutEvent)
    {
        var shift = ShiftOf(layoutEvent.Page - 1);
        _events.Add(layoutEvent.Box is { } box && shift != 0 ? layoutEvent with { Box = box with { X = box.X + shift } } : layoutEvent);
    }

    public void Overflow(LayoutBox box, string? dataPath, string message) =>
        AddEvent(new LayoutEvent(LayoutEventType.Overflow, CurrentPage + 1, box, Origin.Line, dataPath, message));

    public void PlaceLine(
        TextLine line,
        LineMetrics metrics,
        FontStyle style,
        double fontSize,
        double left,
        double top,
        RgbColor color,
        RgbColor linkColor)
    {
        var baseline = top + metrics.Ascent;

        // In the structure, each link is a Link element in the block's element: neighbouring segments with the
        // same link share it, and so does a link continued from the end of the previous line.
        var content = Node;
        var links = line.Segments.Count == 0 ? [] : new StructureNode?[line.Segments.Count];
        for (var index = 0; index < line.Segments.Count; index++)
        {
            var segment = line.Segments[index];
            if (content is not null && segment.Link is { } uri)
            {
                links[index] = index > 0 && line.Segments[index - 1].Link == uri ? links[index - 1]
                    : index == 0 && OpenLink is { } open && open.Uri == uri && open.Node.Parent == content ? open.Node
                    : new StructureNode(StructureRole.Link, content);
            }

            Node = links[index] ?? content;
            var (scale, rise) = segment.Superscript ? TextLayouter.Superscript(segment.Text) : (1, 0);
            Emit(new TextRun(
                segment.Text,
                segment.Style ?? style,
                fontSize * scale,
                left + segment.Offset,
                baseline - (fontSize * rise),
                segment.Width,
                segment.Link is null ? color : linkColor)
            {
                Line = Origin.Line,
                Segments = segment.Sources,
                LineTop = top,
                LineHeight = metrics.LineHeight
            });
        }

        OpenLink = line.Segments.Count != 0 && line.Segments[^1].Link is { } last && links[^1] is { } lastNode
            ? (lastNode, last)
            : null;

        // One clickable area per run of neighbouring segments with the same link, over the line's height.
        for (var i = 0; i < line.Segments.Count; i++)
        {
            if (line.Segments[i].Link is not { } link)
            {
                continue;
            }

            var first = line.Segments[i];
            Node = links[i] ?? content;
            while (i + 1 < line.Segments.Count && line.Segments[i + 1].Link == link)
            {
                i++;
            }

            var end = line.Segments[i];
            // A reference to a note goes to the copy on its page.
            var target = BandPage is null && link[0] == '#' && LinkTargets.TryGetValue(link[1..], out var copy) ? "#" + copy : link;
            Emit(new LinkItem(target, left + first.Offset, top, end.Offset + end.Width - first.Offset, metrics.LineHeight));
        }

        Node = content;
    }
}

/// <summary>What is being placed, for the report: its kind (none for a spacer), line, data paths and table row.</summary>
internal sealed record Origin(LayoutBlockKind? Kind, int? Line, IReadOnlyList<string> DataPaths, int? Row)
{
    public static Origin None { get; } = new(null, null, [], null);
}

/// <summary>A block's part on one page while it is placed: its items and the union of its boxes.</summary>
internal sealed class PartBuilder(LayoutBlockKind kind, int? line, IReadOnlyList<string> dataPaths, int? row, int page)
{
    private double _left = double.PositiveInfinity;
    private double _top = double.PositiveInfinity;
    private double _right = double.NegativeInfinity;
    private double _bottom = double.NegativeInfinity;

    public int Page { get; } = page;

    public List<LaidOutItem> Items { get; } = [];

    public bool Placed => Items.Count != 0 || !double.IsPositiveInfinity(_left);

    public void Extend(double x, double y, double width, double height)
    {
        _left = Math.Min(_left, x);
        _top = Math.Min(_top, y);
        _right = Math.Max(_right, x + width);
        _bottom = Math.Max(_bottom, y + height);
    }

    public PlacedBlock Build()
    {
        var box = double.IsPositiveInfinity(_left)
            ? new LayoutBox(0, 0, 0, 0)
            : new LayoutBox(_left, _top, _right - _left, _bottom - _top);
        return new PlacedBlock(kind, line, box, Items, dataPaths, row);
    }
}
