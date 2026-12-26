using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The laid-out pages of one record, without the PDF: per page the blocks in reading order with their kind, box,
/// template line, data paths and text, and the layout events (overflow, page breaks, repeated table headers, widows,
/// orphans). Built from the same layout that is painted, so its pages and boxes match the PDF. Coordinates are in
/// points from the top-left corner of the page (y grows downwards).
/// </summary>
/// <param name="Template">The template's name.</param>
/// <param name="Record">The record's identifier (<see cref="RenderSettings.RecordId"/>), or <see langword="null"/>.</param>
/// <param name="PageWidth">The page width in points.</param>
/// <param name="PageHeight">The page height in points.</param>
/// <param name="Pages">The pages, in order.</param>
/// <param name="Events">The layout events, in the order layout met them.</param>
public sealed record LayoutReport(
    string Template,
    string? Record,
    double PageWidth,
    double PageHeight,
    IReadOnlyList<LayoutReportPage> Pages,
    IReadOnlyList<LayoutEvent> Events)
{
    /// <summary>The version of the JSON form (<c>reportVersion</c>); it rises with every breaking change of the JSON.</summary>
    public const int Version = 1;

    /// <summary>
    /// The report as JSON: camelCase names, a fixed order of properties and items, numbers in points rounded to two
    /// decimals, indented with <c>\n</c> line ends, so the same input gives the same bytes on every OS.
    /// </summary>
    public string ToJson() => LayoutReportJson.Write(this);

    /// <summary>The report as UTF-8 JSON (<see cref="ToJson"/>), without a byte order mark.</summary>
    public byte[] ToJsonUtf8() => LayoutReportJson.WriteUtf8(this);
}

/// <summary>A page of a <see cref="LayoutReport"/>.</summary>
/// <param name="Number">The 1-based page number.</param>
/// <param name="Blocks">The blocks on the page in reading order: the body first, then the header and the footer.</param>
public sealed record LayoutReportPage(int Number, IReadOnlyList<LayoutReportBlock> Blocks);

/// <summary>
/// A block, or the part of a block on one page: a block that continues on the next page appears on both pages, each
/// part with its own box and text.
/// </summary>
/// <param name="Kind">What the block is.</param>
/// <param name="Line">The 1-based template line it comes from; <see langword="null"/> for the header and footer bands.</param>
/// <param name="Box">The box of the part on this page.</param>
/// <param name="Text">
/// The text of its runs: runs on one line are joined as they are, each further line starts with <c>\n</c>.
/// </param>
/// <param name="DataPaths">The distinct data paths its content was bound from, in order of appearance.</param>
/// <param name="Runs">The text runs, as written in the PDF.</param>
public sealed record LayoutReportBlock(
    LayoutBlockKind Kind,
    int? Line,
    LayoutBox Box,
    string Text,
    IReadOnlyList<string> DataPaths,
    IReadOnlyList<LayoutTextRun> Runs)
{
    /// <summary>
    /// For a <see cref="LayoutBlockKind.TableRow"/>: the 0-based body row, or <see langword="null"/> for the header row.
    /// </summary>
    public int? Row { get; init; }
}

/// <summary>Text written on one baseline in one face, as in the PDF.</summary>
/// <param name="Text">The text, spaces included.</param>
/// <param name="Box">The run's box: its start and width, and the height of its line.</param>
/// <param name="FontSize">The font size in points.</param>
/// <param name="Bold">Whether the face is bold.</param>
/// <param name="Italic">Whether the face is italic.</param>
/// <param name="Code">Whether it is set in the code font.</param>
/// <param name="Segments">The ranges of <paramref name="Text"/> bound from placeholders; fixed text is outside every segment.</param>
public sealed record LayoutTextRun(
    string Text,
    LayoutBox Box,
    double FontSize,
    bool Bold,
    bool Italic,
    bool Code,
    IReadOnlyList<SourceSegment> Segments);

/// <summary>
/// A range of text bound from a placeholder: <paramref name="Offset"/> and <paramref name="Length"/> count UTF-16
/// code units of the text it belongs to.
/// </summary>
/// <param name="Offset">The first character of the range.</param>
/// <param name="Length">The number of characters.</param>
/// <param name="DataPath">
/// The data path the value was bound from, with the record's JSON names and array indexes resolved
/// (<c>lines[2].description</c>).
/// </param>
public sealed record SourceSegment(int Offset, int Length, string DataPath);

/// <summary>A box in points from the top-left corner of the page.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public sealed record LayoutBox(double X, double Y, double Width, double Height);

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
    Footnote
}

/// <summary>Something layout did that a reader may want to check.</summary>
/// <param name="Type">The kind of event.</param>
/// <param name="Page">The 1-based page it happened on (for a page break: the page that starts).</param>
/// <param name="Box">The box concerned (the line, the table cell, the frame, the image), if any.</param>
/// <param name="Line">The template line of the block concerned, if any.</param>
/// <param name="DataPath">The data path of the content concerned, if it came from a placeholder.</param>
/// <param name="Message">What happened, for people; agents use the other fields.</param>
public sealed record LayoutEvent(
    LayoutEventType Type,
    int Page,
    LayoutBox? Box,
    int? Line,
    string? DataPath,
    string Message)
{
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
/// <param name="Pdf">The PDF bytes, the same as <see cref="DocumentTemplate.Render"/> gives.</param>
/// <param name="LayoutReport">The layout report, or <see langword="null"/> when it wasn't asked for.</param>
public sealed record RenderedDocument(byte[] Pdf, LayoutReport? LayoutReport);
