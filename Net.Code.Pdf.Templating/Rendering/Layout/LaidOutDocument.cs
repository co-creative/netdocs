using System.Globalization;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The result of layout: pages of placed items, ready to paint. Coordinates are in points, measured from the
/// top-left corner of the page (y grows downwards); the painter converts them to PDF user space.
/// </summary>
internal sealed record LaidOutDocument(double PageWidth, double PageHeight, IReadOnlyList<LaidOutPage> Pages)
{
    /// <summary>What layout met on the way (overflow, page breaks, ...), in order; the painter ignores them.</summary>
    public IReadOnlyList<LayoutEvent> Events { get; init; } = [];

    /// <summary>The logical structure: an element per block and the element of every content item.</summary>
    public DocumentStructure Structure { get; init; } = new();

    /// <summary>The destinations of internal links (<c>#id</c>) by id, in the order they were placed.</summary>
    public IReadOnlyList<LayoutAnchor> Anchors { get; init; } = [];

    /// <summary>The headings in document order, for the outline.</summary>
    public IReadOnlyList<LaidOutHeading> Headings { get; init; } = [];

    /// <summary>
    /// The page notes that have marks: the page of each reference and of the start of its note, by the note's id, in the order
    /// they were placed.
    /// </summary>
    public IReadOnlyList<(int Page, string Id)> PageNotes { get; init; } = [];

    /// <summary>How many heading levels the outline holds; 0 for no outline.</summary>
    public int OutlineLevels { get; init; }
}

/// <summary>A destination: the point (<see cref="X"/>, <see cref="Top"/>) on page <see cref="Page"/> (from 1).</summary>
internal sealed record LayoutAnchor(string Id, int Page, double X, double Top);

/// <summary>A heading with its level, text and id.</summary>
internal sealed record LaidOutHeading(int Level, string Text, string Id);

internal sealed record LaidOutPage(int Number, IReadOnlyList<LaidOutItem> Items)
{
    /// <summary>
    /// The blocks (or parts of blocks) on the page in reading order, each with the items it placed: what the layout
    /// report describes. Items that belong to no block (the rule of a block quote) are in <see cref="Items"/> only.
    /// </summary>
    public IReadOnlyList<PlacedBlock> Blocks { get; init; } = [];
}

/// <summary>A block's part on one page: its kind, template line, box, data paths (of an image path) and items.</summary>
internal sealed record PlacedBlock(
    LayoutBlockKind Kind,
    int? Line,
    LayoutBox Box,
    IReadOnlyList<LaidOutItem> Items,
    IReadOnlyList<string> DataPaths,
    int? Row);

/// <summary>An item placed on a page.</summary>
internal abstract record LaidOutItem
{
    /// <summary>The template line of the block that placed the item; <see langword="null"/> for bands and quote rules.</summary>
    public int? Line { get; init; }

    /// <summary>The structure element the item belongs to (<see cref="DocumentStructure.NodeOf"/>); not part of its value.</summary>
    internal StructureNode? Element { get; set; }

    public virtual bool Equals(LaidOutItem? other) => other is not null && EqualityContract == other.EqualityContract && Line == other.Line;

    public override int GetHashCode() => HashCode.Combine(EqualityContract, Line);
}

/// <summary>
/// Text written on one baseline, spaces included. <see cref="X"/> is the start of the first glyph and
/// <see cref="Baseline"/> the baseline's distance from the top of the page.
/// </summary>
internal sealed record TextRun(
    string Text,
    FontStyle Style,
    double FontSize,
    double X,
    double Baseline,
    double Width,
    RgbColor Color) : LaidOutItem
{
    /// <summary>The ranges of <see cref="Text"/> bound from placeholders.</summary>
    public IReadOnlyList<SourceSegment> Segments { get; init; } = [];

    /// <summary>The top of the run's line (points from the top of the page).</summary>
    public double LineTop { get; init; }

    /// <summary>The height of the run's line.</summary>
    public double LineHeight { get; init; }
}

/// <summary>
/// A clickable area over the part of a link on one line (top-left corner, width and height in points), linking to
/// <see cref="Uri"/>. It draws nothing: the link's text is a <see cref="TextRun"/> of its own.
/// </summary>
internal sealed record LinkItem(string Uri, double X, double Top, double Width, double Height) : LaidOutItem;

/// <summary>An image scaled into the box with top-left corner (<see cref="X"/>, <see cref="Top"/>).</summary>
internal sealed record ImageItem(string ImagePath, double X, double Top, double Width, double Height) : LaidOutItem;

/// <summary>A straight line.</summary>
internal sealed record LineItem(double X1, double Y1, double X2, double Y2, double Thickness, RgbColor Color) : LaidOutItem;

/// <summary>A rectangle, filled and/or stroked.</summary>
internal sealed record RectangleItem(
    double X,
    double Top,
    double Width,
    double Height,
    RgbColor? Fill,
    RgbColor? Stroke,
    double StrokeWidth) : LaidOutItem;

internal readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor Black { get; } = new(0, 0, 0);

    public static RgbColor White { get; } = new(255, 255, 255);

    public static RgbColor Gray { get; } = new(128, 128, 128);

    /// <summary>The theme accent colour used when <c>theme.accentColor</c> is not set.</summary>
    public static RgbColor DefaultAccent { get; } = new(17, 85, 143);

    /// <summary>Parses <c>#RRGGBB</c>; returns <paramref name="fallback"/> for anything else.</summary>
    public static RgbColor ParseOrDefault(string? raw, RgbColor fallback)
    {
        if (raw is { Length: 7 } &&
            raw[0] == '#' &&
            byte.TryParse(raw.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(raw.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(raw.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return new RgbColor(r, g, b);
        }

        return fallback;
    }
}
