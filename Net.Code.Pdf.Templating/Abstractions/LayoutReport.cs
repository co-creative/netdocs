using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating;

/// <summary>
/// The laid-out pages of one record, without the PDF: per page the blocks in reading order with their kind, box,
/// template line, data paths and text, and the layout events (overflow, page breaks, repeated table headers, widows,
/// orphans). Built from the same layout that is painted, so its pages and boxes match the PDF. Coordinates are in
/// points from the top-left corner of the page (y grows downwards).
/// </summary>
public sealed record LayoutReport
{
    internal LayoutReport(
        string template,
        string? record,
        double pageWidth,
        double pageHeight,
        IReadOnlyList<LayoutReportPage> pages,
        IReadOnlyList<LayoutEvent> events)
    {
        Template = template;
        Record = record;
        PageWidth = pageWidth;
        PageHeight = pageHeight;
        Pages = pages;
        Events = events;
    }

    /// <summary>The template's name.</summary>
    public string Template { get; init; }

    /// <summary>The record's identifier (<see cref="RenderSettings.RecordId"/>), or <see langword="null"/>.</summary>
    public string? Record { get; init; }

    /// <summary>The page width in points.</summary>
    public double PageWidth { get; init; }

    /// <summary>The page height in points.</summary>
    public double PageHeight { get; init; }

    /// <summary>The pages, in order.</summary>
    public IReadOnlyList<LayoutReportPage> Pages { get; init; }

    /// <summary>The layout events, in the order layout met them.</summary>
    public IReadOnlyList<LayoutEvent> Events { get; init; }

    /// <summary>The version of the JSON form (<c>reportVersion</c>); it rises with every breaking change of the JSON.</summary>
    public static int JsonVersion => 1;

    /// <summary>
    /// The report as JSON: camelCase names, a fixed order of properties and items, numbers in points rounded to two
    /// decimals, indented with <c>\n</c> line ends, so the same input gives the same bytes on every OS.
    /// </summary>
    public string ToJson() => LayoutReportJson.Write(this);

    /// <summary>The report as UTF-8 JSON (<see cref="ToJson"/>), without a byte order mark.</summary>
    public byte[] ToJsonUtf8() => LayoutReportJson.WriteUtf8(this);
}

/// <summary>A page of a <see cref="LayoutReport"/>.</summary>
public sealed record LayoutReportPage
{
    internal LayoutReportPage(int number, IReadOnlyList<LayoutReportBlock> blocks)
    {
        Number = number;
        Blocks = blocks;
    }

    /// <summary>The 1-based page number.</summary>
    public int Number { get; init; }

    /// <summary>The blocks on the page in reading order: the body first, then the header and the footer.</summary>
    public IReadOnlyList<LayoutReportBlock> Blocks { get; init; }
}

/// <summary>
/// A block, or the part of a block on one page: a block that continues on the next page appears on both pages, each
/// part with its own box and text.
/// </summary>
public sealed record LayoutReportBlock
{
    internal LayoutReportBlock(
        LayoutBlockKind kind,
        int? line,
        LayoutBox box,
        string text,
        IReadOnlyList<string> dataPaths,
        IReadOnlyList<LayoutTextRun> runs)
    {
        Kind = kind;
        Line = line;
        Box = box;
        Text = text;
        DataPaths = dataPaths;
        Runs = runs;
    }

    /// <summary>What the block is.</summary>
    public LayoutBlockKind Kind { get; init; }

    /// <summary>
    /// The 1-based template line it comes from; <see langword="null"/> for the header and footer bands.
    /// </summary>
    public int? Line { get; init; }

    /// <summary>The box of the part on this page.</summary>
    public LayoutBox Box { get; init; }

    /// <summary>
    /// The text of its runs: runs on one line are joined as they are, each further line starts with <c>\n</c>.
    /// </summary>
    public string Text { get; init; }

    /// <summary>The distinct data paths its content was bound from, in order of appearance.</summary>
    public IReadOnlyList<string> DataPaths { get; init; }

    /// <summary>The text runs, as written in the PDF.</summary>
    public IReadOnlyList<LayoutTextRun> Runs { get; init; }

    /// <summary>
    /// For a <see cref="LayoutBlockKind.TableRow"/>: the 0-based body row, or <see langword="null"/> for the header row.
    /// </summary>
    public int? Row { get; init; }
}

/// <summary>Text written on one baseline in one face, as in the PDF.</summary>
public sealed record LayoutTextRun
{
    internal LayoutTextRun(string text, LayoutBox box, double fontSize, bool bold, bool italic, bool code, IReadOnlyList<SourceSegment> segments)
    {
        Text = text;
        Box = box;
        FontSize = fontSize;
        Bold = bold;
        Italic = italic;
        Code = code;
        Segments = segments;
    }

    /// <summary>The text, spaces included.</summary>
    public string Text { get; init; }

    /// <summary>The run's box: its start and width, and the height of its line.</summary>
    public LayoutBox Box { get; init; }

    /// <summary>The font size in points.</summary>
    public double FontSize { get; init; }

    /// <summary>Whether the face is bold.</summary>
    public bool Bold { get; init; }

    /// <summary>Whether the face is italic.</summary>
    public bool Italic { get; init; }

    /// <summary>Whether it is set in the code font.</summary>
    public bool Code { get; init; }

    /// <summary>The ranges of <see cref="Text"/> bound from placeholders; fixed text is outside every segment.</summary>
    public IReadOnlyList<SourceSegment> Segments { get; init; }
}

/// <summary>
/// A range of text bound from a placeholder: <see cref="Offset"/> and <see cref="Length"/> count UTF-16
/// code units of the text it belongs to.
/// </summary>
public sealed record SourceSegment
{
    // The text, or a DeferredPath until it is read: only a report reads it.
    private readonly object _dataPath;

    internal SourceSegment(int offset, int length, string dataPath)
    {
        Offset = offset;
        Length = length;
        _dataPath = dataPath;
    }

    internal SourceSegment(int offset, int length, DeferredPath dataPath)
    {
        Offset = offset;
        Length = length;
        _dataPath = dataPath;
    }

    /// <summary>The first character of the range.</summary>
    public int Offset { get; init; }

    /// <summary>The number of characters.</summary>
    public int Length { get; init; }

    /// <summary>
    /// The data path the value was bound from, with the record's JSON names and array indexes resolved
    /// (<c>lines[2].description</c>).
    /// </summary>
    public string DataPath
    {
        get => _dataPath as string ?? ((DeferredPath)_dataPath).Text;
        init => _dataPath = value;
    }

    /// <summary>Whether the path still has to be worked out from the record.</summary>
    internal bool IsDeferred => _dataPath is DeferredPath;

    /// <summary>Whether two segments have the same range and data path.</summary>
    public bool Equals(SourceSegment? other) =>
        other is not null && Offset == other.Offset && Length == other.Length && HasPathOf(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Offset, Length, DataPath);

    /// <summary>Whether both come from the same data path.</summary>
    internal bool HasPathOf(SourceSegment other) => ReferenceEquals(_dataPath, other._dataPath) || DataPath == other.DataPath;
}

/// <summary>A box in points from the top-left corner of the page.</summary>
public sealed record LayoutBox
{
    internal LayoutBox(double x, double y, double width, double height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>The left edge.</summary>
    public double X { get; init; }

    /// <summary>The top edge.</summary>
    public double Y { get; init; }

    /// <summary>The width.</summary>
    public double Width { get; init; }

    /// <summary>The height.</summary>
    public double Height { get; init; }
}

/// <summary>What a <see cref="LayoutReportBlock"/> is.</summary>
public enum LayoutBlockKind
{
    /// <summary>A heading.</summary>
    Heading,

    /// <summary>A paragraph (also a positioned <c>:::paragraph</c>).</summary>
    Paragraph,

    /// <summary>A paragraph directly in a list item, or an empty list item; the item's marker is one of its runs.</summary>
    ListItem,

    /// <summary>A paragraph directly in a block quote.</summary>
    Quote,

    /// <summary>A code block.</summary>
    Code,

    /// <summary>A table's part on a page; its rows follow it as <see cref="TableRow"/> blocks.</summary>
    Table,

    /// <summary>A table row (the header row too, see <see cref="LayoutReportBlock.Row"/>).</summary>
    TableRow,

    /// <summary>An image.</summary>
    Image,

    /// <summary>A divider (thematic break).</summary>
    Divider,

    /// <summary>The header band (<c>theme.headerText</c>).</summary>
    Header,

    /// <summary>The footer band (<c>theme.footerText</c> and the page number).</summary>
    Footer,

    /// <summary>A table of contents (<c>:::toc</c>): its entries' titles and page numbers.</summary>
    TableOfContents,

    /// <summary>A note at the bottom of a page (<c>page.footnotes</c>), or its part on that page; its number is one of its runs.</summary>
    Footnote,

    /// <summary>An image's caption.</summary>
    Caption
}

/// <summary>Something layout did that a reader may want to check.</summary>
public sealed record LayoutEvent
{
    internal LayoutEvent(LayoutEventType type, int page, LayoutBox? box, int? line, string? dataPath, string message)
    {
        Type = type;
        Page = page;
        Box = box;
        Line = line;
        DataPath = dataPath;
        Message = message;
    }

    /// <summary>The kind of event.</summary>
    public LayoutEventType Type { get; init; }

    /// <summary>The 1-based page it happened on (for a page break: the page that starts).</summary>
    public int Page { get; init; }

    /// <summary>The box concerned (the line, the table cell, the frame, the image), if any.</summary>
    public LayoutBox? Box { get; init; }

    /// <summary>The template line of the block concerned, if any.</summary>
    public int? Line { get; init; }

    /// <summary>The data path of the content concerned, if it came from a placeholder.</summary>
    public string? DataPath { get; init; }

    /// <summary>What happened, for people; agents use the other fields.</summary>
    public string Message { get; init; }

    /// <summary>For a <see cref="LayoutEventType.PageBreak"/>: why the page ended.</summary>
    public PageBreakCause? Cause { get; init; }
}

/// <summary>The kinds of <see cref="LayoutEvent"/>; the JSON writes them as <c>OVERFLOW</c>, <c>PAGE_BREAK</c>, ...</summary>
public enum LayoutEventType
{
    /// <summary>
    /// Content wider or taller than its box: a word broken because it didn't fit its line (or table cell), a glyph
    /// wider than the line, text taller than its frame's height, a positioned frame or image past the page edge.
    /// </summary>
    Overflow,

    /// <summary>A page ended and the next one started; see <see cref="LayoutEvent.Cause"/>.</summary>
    PageBreak,

    /// <summary>A table's header row repeated at the top of a page.</summary>
    HeaderRepeated,

    /// <summary>The last line of a paragraph alone at the top of a page.</summary>
    Widow,

    /// <summary>The first line of a paragraph alone at the bottom of a page.</summary>
    Orphan
}

/// <summary>Why a page ended.</summary>
public enum PageBreakCause
{
    /// <summary>The next content didn't fit on the page.</summary>
    Content,

    /// <summary>A <c>:::pagebreak</c> in the template.</summary>
    Explicit,

    /// <summary>A heading, or another block kept with the next, moved to the next page to stay with the start of the block after it.</summary>
    KeepWithNext
}

/// <summary>A rendered record: the PDF and, when <see cref="RenderSettings.IncludeLayoutReport"/> is set, its layout report.</summary>
public sealed record RenderedDocument
{
    internal RenderedDocument(byte[] pdf, LayoutReport? layoutReport)
    {
        Pdf = pdf;
        LayoutReport = layoutReport;
    }

    /// <summary>The PDF bytes, the same as <see cref="DocumentTemplate.Render"/> gives.</summary>
    public byte[] Pdf { get; init; }

    /// <summary>The layout report, or <see langword="null"/> when it wasn't asked for.</summary>
    public LayoutReport? LayoutReport { get; init; }
}
