using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

internal enum TextAlignment
{
    Left,
    Center,
    Right,
    Justify
}

internal readonly record struct TextStyle(double FontSize, bool Bold, bool Italic, string? Family = null)
{
    public FontStyle Face => new(Bold, Italic, Family: Family);
}

/// <summary>An absolute position on the page (points from the top-left corner), outside the flow.</summary>
internal sealed record FramePosition(double Left, double Top, double? Width, double? Height, bool Border, double Padding)
{
    /// <summary>The pages the block is on: the page it is placed on, and with <c>pages=all</c> or <c>following</c> every later one.</summary>
    public PageRepeat Pages { get; init; }
}

/// <summary><c>pages=</c> of a positioned block.</summary>
internal enum PageRepeat
{
    /// <summary>Only the page it is placed on.</summary>
    This,

    /// <summary>That page and every later page.</summary>
    All,

    /// <summary>Every later page, not the one it is placed on.</summary>
    Following,
}

/// <summary>
/// A frame around a paragraph in the flow (points): padding on every side and an optional border, drawn once per page
/// the paragraph is on.
/// </summary>
internal sealed record FlowFrame(bool Border, double Padding);

/// <summary>
/// A block of the bound document with its defaults resolved and lengths in points: the typed input of the layout
/// engine. <see cref="Index"/> is the block's position in <see cref="DocumentTemplateSpec.Blocks"/>, for errors.
/// </summary>
internal abstract record LayoutBlock(int Index)
{
    /// <summary>The block quotes and list items around the block, outermost first.</summary>
    public IReadOnlyList<LayoutContainer> Containers { get; init; } = [];

    /// <summary>How far the containers indent the block (points).</summary>
    public double Indent => Containers.Sum(container => container.Indent);

    /// <summary>How far the containers keep the block from the end edge (points): a boxed quote's padding.</summary>
    public double RightIndent => Containers.Sum(container => container.RightIndent);

    /// <summary>
    /// Extra space before the block (points), from blank lines in the template: left out at the top of a page, and
    /// ignored by positioned blocks.
    /// </summary>
    public double SpaceBefore { get; init; }

    /// <summary>The template line the block comes from (0 when unknown).</summary>
    public int Line { get; init; }

    /// <summary>Space after the block where boxed quotes end, for a block without a space after of its own (points).</summary>
    public double SpaceAfterQuote { get; init; }

    /// <summary>Whether the block stays on one page when it fits on one (<c>keepTogether</c>).</summary>
    public bool KeepWhole { get; init; }

    /// <summary>Whether the block stays with the start of the block after it.</summary>
    public bool KeepWithNext { get; init; }

    /// <summary>The <c>:::group</c>s around the block that keep their blocks on one page, outermost first.</summary>
    public IReadOnlyList<DocumentGroupSpec> Groups { get; init; } = [];
}

/// <summary>
/// A block quote or a list item around flow blocks; one instance per container, shared by its blocks. A list item's
/// <see cref="Marker"/> is right-aligned in a column <see cref="MarkerColumn"/> wide at the item's start edge, and its
/// content starts <see cref="Indent"/> from that edge.
/// </summary>
internal sealed class LayoutContainer(DocumentContainerKind kind, double indent, string? marker = null, double markerColumn = 0)
{
    public DocumentContainerKind Kind { get; } = kind;

    /// <summary>The list a list item belongs to (shared by its items, compared by reference); null for a block quote.</summary>
    public object? List { get; init; }

    /// <summary>The space at the start (points). The engine sets a column's, which depends on the text width.</summary>
    public double Indent { get; set; } = indent;

    /// <summary>For a column: its place in the row (compared by reference), with the row it belongs to.</summary>
    public DocumentContainerSpec? Column { get; init; }

    public string? Marker { get; } = marker;

    public double MarkerColumn { get; } = markerColumn;

    /// <summary>The marker's size (the list style's); 0 for the base font size.</summary>
    public double MarkerFontSize { get; init; }

    /// <summary>The marker's colour (the list style's); null for the text colour.</summary>
    public RgbColor? MarkerColor { get; init; }

    /// <summary>Whether all blocks in the quote or list item stay on one page when they fit on one.</summary>
    public bool KeepWhole { get; init; }

    /// <summary>The space kept from the end edge (points): a boxed quote's padding.</summary>
    public double RightIndent { get; set; }

    /// <summary>A block quote's box (<c>styles.quote</c> background, border, padding); null for the plain left rule.</summary>
    public QuoteBox? Box { get; init; }
}

/// <summary>A block quote's border: the left rule, a frame on four sides, or none.</summary>
internal enum QuoteBorder
{
    Left,
    Box,
    None
}

/// <summary>How a block quote is drawn when its style sets a background, border or padding (points).</summary>
internal sealed record QuoteBox(RgbColor? Background, QuoteBorder Border, RgbColor? BorderColor, double Padding);

/// <summary>
/// A heading or a paragraph: styled spans whose faces already include the block's own bold and italic
/// (<see cref="Style"/> gives the size and the face of plain text). A heading (<see cref="KeepTogether"/>) keeps its
/// lines together and with the first line of the next block (it moves to the next page with it); a paragraph splits
/// between lines.
/// </summary>
internal sealed record TextBlock(
    int Index,
    IReadOnlyList<StyledText> Spans,
    TextStyle Style,
    TextAlignment Alignment,
    double SpaceAfter,
    bool KeepTogether,
    FramePosition? Position) : LayoutBlock(Index)
{
    /// <summary>The heading level (1 to 6), or 0 for a paragraph.</summary>
    public int HeadingLevel { get; init; }

    /// <summary>The page a heading starts: <c>true</c> (the next), <c>right</c> or <c>left</c>; null for none.</summary>
    public string? PageBreakBefore { get; init; }

    /// <summary>For a heading: the bands its page keeps (false leaves one out); null for all.</summary>
    public PageBandsBlock? Bands { get; init; }

    /// <summary>Whether the paragraph is the caption of the image before it.</summary>
    public bool Caption { get; init; }

    /// <summary>The first-line indent when the floating image before the paragraph has moved to a later page.</summary>
    public double IndentAfterFloat { get; init; }

    /// <summary>The style's space before (points), which a heading with <see cref="PageBreakBefore"/> keeps at the top of its page.</summary>
    public double PageTopSpace { get; init; }

    /// <summary>The id of the destination at the block's first line (a heading's id, a note's), or null.</summary>
    public string? Anchor { get; init; }

    /// <summary>Whether this is a note for the bottom of the page that refers to it, not part of the flow.</summary>
    public bool PageNote { get; init; }

    /// <summary>For a page note made for one reference: its label. A page has one note for each label.</summary>
    public string? NoteLabel { get; init; }

    /// <summary>The frame of a paragraph in the flow (<c>border</c>, <c>padding</c> without a position), or null.</summary>
    public FlowFrame? Frame { get; init; }

    /// <summary>The text colour (the element's style); null for the theme's text colour.</summary>
    public RgbColor? Color { get; init; }

    /// <summary>The frame's padding, or 0.</summary>
    public double FramePadding => Frame?.Padding ?? 0;

    /// <summary>The line height as a multiple of the font size; null for the fonts' own line spacing.</summary>
    public double? LineHeight { get; init; }

    /// <summary>The element style's <c>hyphenate</c> (<c>true</c>, <c>false</c> or a language); null for the theme's.</summary>
    public string? Hyphenate { get; init; }

    /// <summary>The element style's <c>evenSpacing</c>; null for the theme's.</summary>
    public bool? EvenSpacing { get; init; }

    /// <summary>The indent of the first line (points): set on a paragraph that follows another paragraph.</summary>
    public double FirstLineIndent { get; init; }
}

/// <summary>A table column; the header cell's spans already carry the header row's bold face.</summary>
internal sealed record TableColumn(IReadOnlyList<StyledText> Header, double? Width, TextAlignment Alignment);

/// <summary>Cell borders: every cell framed, a rule under every row, or none.</summary>
internal enum TableBorders
{
    Grid,
    Rows,
    None
}

/// <summary>
/// The rows of a table, each made when it is asked for: a long table's rows are laid out one by one, so they needn't all be in
/// memory at once.
/// </summary>
internal sealed class TableRows(int count, Func<int, IReadOnlyList<StyledText>[]> row) : IReadOnlyList<IReadOnlyList<StyledText>[]>
{
    public int Count => count;

    public IReadOnlyList<StyledText>[] this[int index] => row(index);

    public IEnumerator<IReadOnlyList<StyledText>[]> GetEnumerator() => Enumerable.Range(0, count).Select(row).GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

internal sealed record TableBlock(
    int Index,
    IReadOnlyList<TableColumn> Columns,
    IReadOnlyList<IReadOnlyList<StyledText>[]> Rows,
    bool Zebra,
    bool HeaderRow = true,
    TableBorders Borders = TableBorders.Grid) : LayoutBlock(Index)
{
    /// <summary>Whether a row that doesn't fit in the room left is split over the pages; without it only one taller than a page is.</summary>
    public bool SplitRows { get; init; }

    /// <summary>The header row's text (null: the base size, bold).</summary>
    public TextStyle? HeaderStyle { get; init; }

    /// <summary>The body rows' text (null: the base size, regular).</summary>
    public TextStyle? BodyStyle { get; init; }

    /// <summary>The header text colour; null for white.</summary>
    public RgbColor? HeaderColor { get; init; }

    /// <summary>The header row's fill; null for the accent colour.</summary>
    public RgbColor? HeaderBackground { get; init; }

    /// <summary>The body text colour; null for the theme's text colour.</summary>
    public RgbColor? BodyColor { get; init; }
}

internal sealed record ImageBlock(
    int Index,
    string ImagePath,
    double? Width,
    double? Height,
    bool KeepAspectRatio,
    TextAlignment Alignment,
    FramePosition? Position) : LayoutBlock(Index)
{
    /// <summary>The data paths the image path was bound from.</summary>
    public IReadOnlyList<string> DataPaths { get; init; } = [];

    /// <summary>Whether the next block is the image's caption, which must start on the same page.</summary>
    public bool KeepWithCaption { get; init; }

    /// <summary>The alternative text; empty or <see langword="null"/> for a decorative image.</summary>
    public string? Alt { get; init; }

    /// <summary>The URI or <c>#id</c> a click on the image goes to, if any.</summary>
    public string? Link { get; init; }

    /// <summary>
    /// Whether the image, with its caption, goes to the top of the next page when it doesn't fit on this one, and the
    /// blocks after it fill this page. Not in a list, a quote or a group kept together.
    /// </summary>
    public bool Floats { get; init; }

    /// <summary>Whether a floating image is placed before the next heading of its section's level or a higher one.</summary>
    public bool FloatsInSection { get; init; }

    /// <summary>The space below the image; one with a caption has the usual gap there, and the caption takes this.</summary>
    public double SpaceAfter { get; init; } = LayoutEngine.ImageSpaceAfter;
}

/// <summary>A divider: a line, or the lines of <see cref="Ornament"/>.</summary>
internal sealed record DividerBlock(int Index) : LayoutBlock(Index)
{
    public double Thickness { get; init; } = LayoutEngine.DividerThickness;

    /// <summary>The line's width (points); null for the text width.</summary>
    public double? Width { get; init; }

    public TextAlignment Alignment { get; init; } = TextAlignment.Center;

    /// <summary>The colour of the line or the text; null for the accent colour.</summary>
    public RgbColor? Color { get; init; }

    public double SpaceAfter { get; init; } = LayoutEngine.DividerSpaceAfter;

    /// <summary>The text printed instead of a line; null for a line.</summary>
    public TextBlock? Ornament { get; init; }

    /// <summary>Whether the divider is left out where a page ends just before it.</summary>
    public bool LeaveOutAtPageTop { get; init; }
}

/// <summary>A table of contents: its entries in the paragraph style, each linked to its heading.</summary>
internal sealed record TocBlock(int Index, IReadOnlyList<DocumentTocEntrySpec> Entries, TextStyle Style, double SpaceAfter) : LayoutBlock(Index)
{
    /// <summary>The text colour (the paragraph style's); null for the theme's text colour.</summary>
    public RgbColor? Color { get; init; }

    /// <summary>The line height as a multiple of the font size (the paragraph style's); null for the font's own.</summary>
    public double? LineHeight { get; init; }
}

internal sealed record SpacerBlock(int Index, double Height) : LayoutBlock(Index);

/// <summary>A page break; <paramref name="Side"/> right or left starts on an odd or even page, null on the next page.</summary>
internal sealed record PageBreakBlock(int Index, string? Side = null) : LayoutBlock(Index);

/// <summary>A <c>:::page</c> directive: which bands the page it is on keeps (false leaves one out).</summary>
internal sealed record PageBandsBlock(int Index, bool Header, bool Footer, bool PageNumber) : LayoutBlock(Index);

/// <summary>A code block: its lines in the code font, spaces kept, broken at the character that no longer fits.</summary>
internal sealed record CodeBlock(int Index, string Text, double FontSize, double SpaceAfter) : LayoutBlock(Index)
{
    /// <summary>The family of the code style; null for the code font.</summary>
    public string? Family { get; init; }

    /// <summary>The text colour; null for the theme's text colour.</summary>
    public RgbColor? Color { get; init; }

    /// <summary>The ranges of <see cref="Text"/> bound from placeholders.</summary>
    public IReadOnlyList<SourceSegment> Segments { get; init; } = [];
}

/// <summary>A list item without content: one empty line that shows the item's marker.</summary>
internal sealed record EmptyItemBlock(int Index, double FontSize, double SpaceAfter) : LayoutBlock(Index);

/// <summary>Maps the string-typed <see cref="DocumentBlockSpec"/> onto typed layout blocks.</summary>
internal static class LayoutBlockMapper
{
    public const double PointsPerCentimeter = 72d / 2.54d;

    // Spacing after flow blocks, as with the previous (MigraDoc) renderer.
    public const double HeadingSpaceAfter = 0.25 * PointsPerCentimeter;
    public const double ParagraphSpaceAfter = 0.15 * PointsPerCentimeter;
    public const double DefaultSpacerHeight = 0.2 * PointsPerCentimeter;

    /// <summary>The indent of a block quote's content.</summary>
    public const double QuoteIndent = 0.6 * PointsPerCentimeter;

    /// <summary>The space between a list marker's column and the item's content.</summary>
    public const double MarkerGap = 0.25 * PointsPerCentimeter;

    /// <summary>
    /// Maps every block; <paramref name="markerFont"/> (the regular face, at <paramref name="baseFontSize"/>) measures
    /// list markers for their column, with the fallback fonts of <paramref name="resources"/> when given.
    /// </summary>
    public static IReadOnlyList<LayoutBlock> Map(
        IReadOnlyList<DocumentBlockSpec> blocks,
        double baseFontSize,
        IFontMetrics markerFont,
        IReadOnlyDictionary<string, DocumentStyleSpec>? styles = null,
        double? lineHeight = null,
        ILayoutResources? resources = null)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(markerFont);
        Func<string, double, double> measureMarker = resources is null
            ? (text, size) => markerFont.MeasureWidth(text, size)
            : (text, size) => TextLayouter.Runs(new StyledText(text, FontStyle.Regular), resources, size) is var runs ? runs[^1].Offset + runs[^1].Width : 0;
        styles ??= new Dictionary<string, DocumentStyleSpec>(StringComparer.OrdinalIgnoreCase);
        var marker = ElementStyles.ListMarker(baseFontSize, styles);
        var quote = MapQuoteBox(styles.GetValueOrDefault("quote"));
        var keepQuote = styles.GetValueOrDefault("quote")?.KeepTogether == true;
        var keepItem = styles.GetValueOrDefault("list")?.KeepTogether == true;

        var containers = new Dictionary<DocumentContainerSpec, LayoutContainer>(ReferenceEqualityComparer.Instance);
        var columns = new Dictionary<DocumentListSpec, double>(ReferenceEqualityComparer.Instance);
        var result = new List<LayoutBlock>(blocks.Count);
        for (var index = 0; index < blocks.Count; index++)
        {
            var block = Map(blocks[index], index, baseFontSize, styles, lineHeight) with { Line = blocks[index].Line };
            if (blocks[index].ExtraLinesBefore > 0)
            {
                block = block with { SpaceBefore = block.SpaceBefore + (blocks[index].ExtraLinesBefore * markerFont.LineHeight(baseFontSize)) };
            }

            // The innermost :::group decides over the styles.
            var groups = blocks[index].Groups;
            var lifted = groups.Count > 0 && !groups[^1].KeepTogether;
            if (lifted && blocks[index].KeepTogether != true)
            {
                block = block with { KeepWhole = false };
            }

            block = block with { Groups = groups.Any(group => group.KeepTogether) ? [.. groups.Where(group => group.KeepTogether)] : [] };
            if (blocks[index].Containers is { Count: > 0 } path)
            {
                block = block with
                {
                    Containers = path.Select(container => MapContainer(
                        container,
                        containers,
                        columns,
                        container.List?.Notes is { } place ? ElementStyles.FootnoteMarker(place, baseFontSize, styles) : marker,
                        measureMarker,
                        quote,
                        !lifted && (container.Kind == DocumentContainerKind.Quote ? keepQuote : keepItem))).ToArray()
                };
            }

            // A column is part of a page: a heading in one can't start a page.
            if (block is TextBlock { PageBreakBefore: not null } && block.Containers.Any(container => container.Kind == DocumentContainerKind.Column))
            {
                block = (TextBlock)block with { PageBreakBefore = null };
            }

            // The space a figure sets below it is below its caption.
            if (block is TextBlock { Caption: true } caption && index > 0 && ImageLook(blocks[index - 1], styles).SpaceAfterCm is { } below)
            {
                block = caption with { SpaceAfter = Points(below) };
            }

            if (block is ImageBlock { Position: null } image && index + 1 < blocks.Count && blocks[index + 1].Caption)
            {
                block = image with { KeepWithCaption = true };
            }

            if (block is ImageBlock { Floats: true } floating && (block.Containers.Count > 0 || block.Groups.Count > 0))
            {
                block = floating with { Floats = false };
            }

            if (block is TextBlock text && Following(blocks, index) is { } follows)
            {
                var indent = Points(blocks[index].Look?.FirstLineIndentCm ?? ElementStyles.Paragraph(blocks[index].Containers, baseFontSize, styles).FirstLineIndentCm);
                block = follows == index - 1 ? text with { FirstLineIndent = indent } : text with { IndentAfterFloat = indent };
            }

            result.Add(block);
        }

        ApplyListSpacing(blocks, result);
        ApplyQuoteSpace(blocks, result, styles.GetValueOrDefault("quote"));
        ApplyKeepWithNext(blocks, result, styles.GetValueOrDefault("quote")?.KeepWithNext == true, styles.GetValueOrDefault("list")?.KeepWithNext == true);
        return result;
    }

    // keepWithNext of a quote, a list item or a :::group holds for its last block; an image's caption stays with the
    // image, so the image takes it.
    private static void ApplyKeepWithNext(IReadOnlyList<DocumentBlockSpec> specs, List<LayoutBlock> blocks, bool quotes, bool items)
    {
        for (var index = 0; index < blocks.Count; index++)
        {
            var after = index + 1 < specs.Count ? specs[index + 1] : null;
            var keep = (specs[index].Containers ?? [])
                .Where(container => container.Kind != DocumentContainerKind.Column && after?.Containers?.Contains(container) != true)
                .Any(container => container.Kind == DocumentContainerKind.Quote ? quotes : items);
            var group = specs[index].Groups
                .Where(group => group.KeepWithNext is not null && after?.Groups.Contains(group) != true)
                .Select(group => group.KeepWithNext)
                .FirstOrDefault();
            if (!keep && group is null)
            {
                continue;
            }

            var target = specs[index].Caption && index > 0 && blocks[index - 1] is ImageBlock ? index - 1 : index;
            blocks[target] = blocks[target] with { KeepWithNext = group ?? true };
        }
    }

    // A quote style that sets any of background, border, borderColor or padding draws a box; otherwise the rule.
    private static QuoteBox? MapQuoteBox(DocumentStyleSpec? quote)
    {
        if (quote is null || (quote.Background is null && quote.Border is null && quote.BorderColor is null && quote.PaddingCm is null))
        {
            return null;
        }

        var border = quote.Border?.ToLowerInvariant() switch
        {
            "box" => QuoteBorder.Box,
            "none" => QuoteBorder.None,
            _ => QuoteBorder.Left,
        };
        return new QuoteBox(ParseColor(quote.Background), border, ParseColor(quote.BorderColor), Points(quote.PaddingCm));
    }

    /// <summary>
    /// A boxed quote's padding above its first block and below its last: added to their space, so the box reaches
    /// that far beyond the text. The space around the whole quote (<c>boxSpaceBefore</c>, <c>boxSpaceAfter</c>) goes
    /// there too, outside the box; quotes that start or end together have the outer one's only, above or below them all.
    /// </summary>
    private static void ApplyQuoteSpace(IReadOnlyList<DocumentBlockSpec> specs, List<LayoutBlock> blocks, DocumentStyleSpec? style)
    {
        var spaceBefore = Points(style?.BoxSpaceBeforeCm);
        var spaceAfter = Points(style?.BoxSpaceAfterCm);
        for (var index = 0; index < blocks.Count; index++)
        {
            var previous = index > 0 ? specs[index - 1].Containers ?? [] : [];
            var next = index + 1 < specs.Count ? specs[index + 1].Containers ?? [] : [];
            var before = 0d;
            var after = 0d;
            var starts = false;
            var ends = false;
            for (var level = 0; level < blocks[index].Containers.Count; level++)
            {
                if (blocks[index].Containers[level] is not { Kind: DocumentContainerKind.Quote } quote)
                {
                    continue;
                }

                var spec = specs[index].Containers![level];
                var padding = quote.Box?.Padding ?? 0;
                starts |= !previous.Contains(spec);
                ends |= !next.Contains(spec);
                before += previous.Contains(spec) ? 0 : padding;
                after += next.Contains(spec) ? 0 : padding;
            }

            before += starts ? spaceBefore : 0;
            after += ends ? spaceAfter : 0;
            blocks[index] = blocks[index] with { SpaceBefore = blocks[index].SpaceBefore + before };
            blocks[index] = (blocks[index], after) switch
            {
                (_, 0) => blocks[index],
                (TextBlock text, _) => text with { SpaceAfter = text.SpaceAfter + after },
                (EmptyItemBlock empty, _) => empty with { SpaceAfter = empty.SpaceAfter + after },
                (CodeBlock code, _) => code with { SpaceAfter = code.SpaceAfter + after },
                _ => blocks[index] with { SpaceAfterQuote = after },
            };
        }
    }

    // A flow paragraph directly after another flow paragraph in the same containers: a book indents its first line.
    // After a heading, list, quote, image, table, code block, divider, directive or the start, it isn't.
    private static bool FollowsParagraph(IReadOnlyList<DocumentBlockSpec> blocks, int index) => FollowsParagraph(blocks, index, index - 1);

    // The paragraph the one at index continues: the block before it, or the one before a floating image; else null.
    private static int? Following(IReadOnlyList<DocumentBlockSpec> blocks, int index)
    {
        if (index == 0 || FollowsParagraph(blocks, index))
        {
            return index == 0 ? null : index - 1;
        }

        var before = index - 1;
        while (before > 0 && Is(blocks[before], DocumentBlockTypes.Spacer))
        {
            before--;
        }

        while (before >= 0 && (blocks[before].Float || (blocks[before].Caption && before > 0 && blocks[before - 1].Float)))
        {
            before--;
        }

        return before >= 0 && before < index - 1 && blocks[before + 1].Float && FollowsParagraph(blocks, index, before) ? before : null;
    }

    private static bool FollowsParagraph(IReadOnlyList<DocumentBlockSpec> blocks, int index, int before)
    {
        static bool IsFlowParagraph(DocumentBlockSpec block) =>
            block.Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase) && !block.Caption &&
            block.LeftCm is null && block.TopCm is null && block.Border != true && block.PaddingCm is null;

        if (before < 0 || !IsFlowParagraph(blocks[index]) || !IsFlowParagraph(blocks[before]))
        {
            return false;
        }

        var path = blocks[index].Containers ?? [];
        var previous = blocks[before].Containers ?? [];
        return path.Count == previous.Count && path.Zip(previous).All(pair => ReferenceEquals(pair.First, pair.Second));
    }

    private static LayoutContainer MapContainer(
        DocumentContainerSpec container,
        Dictionary<DocumentContainerSpec, LayoutContainer> containers,
        Dictionary<DocumentListSpec, double> columns,
        DocumentStyleSpec marker,
        Func<string, double, double> measureMarker,
        QuoteBox? quote,
        bool keepWhole)
    {
        var fontSize = marker.FontSize!.Value;
        if (containers.TryGetValue(container, out var mapped))
        {
            return mapped;
        }

        if (container.Kind == DocumentContainerKind.Column)
        {
            mapped = new LayoutContainer(DocumentContainerKind.Column, 0) { Column = container };
        }
        else if (container.Kind == DocumentContainerKind.Quote)
        {
            // A boxed quote with padding: the text starts that far inside the box (and the rule), and keeps it on the right.
            mapped = quote is { Padding: > 0 } box
                ? new LayoutContainer(DocumentContainerKind.Quote, box.Padding + (box.Border == QuoteBorder.Left ? LayoutEngine.QuoteRuleWidth : 0))
                {
                    RightIndent = box.Padding,
                    Box = box,
                    KeepWhole = keepWhole,
                }
                : new LayoutContainer(DocumentContainerKind.Quote, QuoteIndent) { Box = quote, KeepWhole = keepWhole };
        }
        else
        {
            var list = container.List ?? throw new InvalidOperationException("A list item needs its list.");
            if (!columns.TryGetValue(list, out var column))
            {
                column = list.Markers.Select(marker => measureMarker(marker, fontSize)).DefaultIfEmpty(0).Max();
                columns[list] = column;
            }

            mapped = new LayoutContainer(DocumentContainerKind.ListItem, column + MarkerGap, container.Marker, column)
            {
                List = list,
                KeepWhole = keepWhole,
                MarkerFontSize = fontSize,
                MarkerColor = ParseColor(marker.Color),
            };
        }

        containers[container] = mapped;
        return mapped;
    }

    /// <summary>
    /// List spacing: a paragraph directly in an item of a tight list has no space after it. Where an item ends, the
    /// next item follows after nothing (tight) or the paragraph gap (loose); where a whole list ends, the paragraph gap
    /// follows. An outer list's rule wins over an inner one's at the same place.
    /// </summary>
    private static void ApplyListSpacing(IReadOnlyList<DocumentBlockSpec> specs, List<LayoutBlock> blocks)
    {
        for (var index = 0; index < blocks.Count; index++)
        {
            var path = specs[index].Containers ?? [];
            if (path.Count == 0)
            {
                continue;
            }

            var next = index + 1 < specs.Count ? specs[index + 1].Containers ?? [] : [];
            double? gap = null;
            if (path[^1] is { Kind: DocumentContainerKind.ListItem, List.Tight: true } &&
                specs[index].Type.Equals(DocumentBlockTypes.Paragraph, StringComparison.OrdinalIgnoreCase))
            {
                gap = 0;
            }

            for (var level = path.Count - 1; level >= 0 && !next.Contains(path[level]); level--)
            {
                if (path[level] is { Kind: DocumentContainerKind.ListItem, List: { } list })
                {
                    var listContinues = next.Any(container => ReferenceEquals(container.List, list));
                    gap = listContinues && list.Tight ? 0 : ListGap(blocks[index]);
                }
            }

            blocks[index] = (blocks[index], gap) switch
            {
                (TextBlock text, { } value) => text with { SpaceAfter = value },
                (EmptyItemBlock empty, { } value) => empty with { SpaceAfter = value },
                (CodeBlock code, { } value) => code with { SpaceAfter = value },
                _ => blocks[index]
            };
        }
    }

    // The gap after a block where its list item or list ends: its own space after (a paragraph's, from its style),
    // the paragraph gap for anything else.
    private static double ListGap(LayoutBlock block) => block switch
    {
        TextBlock { HeadingLevel: 0 } text => text.SpaceAfter,
        CodeBlock code => code.SpaceAfter,
        EmptyItemBlock empty => empty.SpaceAfter,
        _ => ParagraphSpaceAfter,
    };

    private static RgbColor? ParseColor(string? raw) => raw is null ? null : RgbColor.ParseOrDefault(raw, RgbColor.Black);

    private static double Points(double? cm) => (cm ?? 0) * PointsPerCentimeter;

    private static DocumentStyleSpec ImageLook(DocumentBlockSpec block, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        (block.Look ?? DocumentStyleSpec.Empty).Over(styles.GetValueOrDefault("image"));

    // The divider above endnotes sets an empty look: it keeps the built-in one.
    private static DocumentStyleSpec DividerLook(DocumentBlockSpec block, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        ReferenceEquals(block.Look, DocumentStyleSpec.Empty) ? DocumentStyleSpec.Empty : (block.Look ?? DocumentStyleSpec.Empty).Over(styles.GetValueOrDefault("divider"));

    private static DividerBlock MapDivider(int index, DocumentStyleSpec style, double baseFontSize)
    {
        var alignment = style.Alignment is { } own ? ParseAlignment(own) : TextAlignment.Center;
        var text = new TextStyle(style.FontSize ?? baseFontSize, Bold: false, Italic: false, style.FontName);
        return new DividerBlock(index)
        {
            SpaceBefore = style.SpaceBeforeCm is { } before ? Points(before) : LayoutEngine.DividerSpaceBefore,
            SpaceAfter = style.SpaceAfterCm is { } after ? Points(after) : LayoutEngine.DividerSpaceAfter,
            Thickness = style.Thickness ?? LayoutEngine.DividerThickness,
            Width = style.WidthCm is { } width ? Points(width) : null,
            Alignment = alignment,
            Color = ParseColor(style.Color),
            LeaveOutAtPageTop = style.AtPageTop == false,
            Ornament = string.IsNullOrWhiteSpace(style.Text)
                ? null
                : new TextBlock(index, [new StyledText(style.Text, text.Face)], text, alignment, 0, KeepTogether: false, Position: null) { Hyphenate = "false" },
        };
    }

    // A heading or paragraph: its element style, with the directive's own attributes (on the block) over it.
    private static TextBlock MapText(DocumentBlockSpec block, int index, DocumentStyleSpec element, bool heading, double? lineHeight)
    {
        element = block.Look?.Over(element) ?? element;
        var style = new TextStyle(
            element.FontSize!.Value,
            element.Bold!.Value,
            element.Italic!.Value,
            element.FontName);
        return new TextBlock(
            index,
            MapSpans(block, style),
            style,
            ParseAlignment(block.Alignment ?? element.Alignment),
            Points(element.SpaceAfterCm),
            KeepTogether: heading,
            MapPosition(block))
        {
            HeadingLevel = heading ? Math.Clamp(block.Level ?? 1, 1, 6) : 0,
            Anchor = block.Id,
            Frame = heading ? null : MapFlowFrame(block),
            Color = ParseColor(element.Color),
            SpaceBefore = Points(element.SpaceBeforeCm),
            LineHeight = element.LineHeight ?? lineHeight,
            Hyphenate = element.Hyphenate,
            EvenSpacing = element.EvenSpacing,
            KeepWhole = !heading && (block.KeepTogether ?? element.KeepTogether) == true,
            KeepWithNext = !heading && (block.KeepWithNext ?? element.KeepWithNext ?? (block.Text ?? string.Empty).TrimEnd().EndsWith(':')),
            PageBreakBefore = heading && element.PageBreakBefore is { } side and not "false" ? side : null,
            Caption = block.Caption,
            Bands = heading && (element.ShowHeader ?? element.ShowFooter ?? element.ShowPageNumber) is not null
                ? new PageBandsBlock(index, element.ShowHeader ?? true, element.ShowFooter ?? true, element.ShowPageNumber ?? true)
                : null,
        };
    }

    private static LayoutBlock Map(
        DocumentBlockSpec block,
        int index,
        double baseFontSize,
        IReadOnlyDictionary<string, DocumentStyleSpec> styles,
        double? lineHeight)
    {
        if (Is(block, DocumentBlockTypes.Heading))
        {
            return MapText(block, index, ElementStyles.Heading(block.Level ?? 1, baseFontSize, styles), heading: true, lineHeight) with
            {
                PageTopSpace = Points(block.Look?.SpaceBeforeCm ?? ElementStyles.HeadingSpaceBefore(block.Level ?? 1, styles))
            };
        }

        if (Is(block, DocumentBlockTypes.Paragraph))
        {
            var element = block.Caption ? ElementStyles.Caption(block.Containers, baseFontSize, styles)
                : block.Footnote ? ElementStyles.Footnote(block.Containers, baseFontSize, styles)
                : ElementStyles.Paragraph(block.Containers, baseFontSize, styles);
            return MapText(block, index, element, heading: false, lineHeight) with
            {
                PageNote = block.Footnote && block.Containers is [.., { List.Notes: DocumentNotePlace.PageBottom }],
                NoteLabel = block.FootnoteLabel
            };
        }

        if (Is(block, DocumentBlockTypes.Table))
        {
            var headerStyle = ElementStyles.TableHeader(baseFontSize, styles);
            var bodyStyle = ElementStyles.TableBody(baseFontSize, styles);
            var header = new TextStyle(headerStyle.FontSize!.Value, headerStyle.Bold!.Value, headerStyle.Italic!.Value, headerStyle.FontName);
            var body = new TextStyle(bodyStyle.FontSize!.Value, bodyStyle.Bold!.Value, bodyStyle.Italic!.Value, bodyStyle.FontName);
            var columns = (block.Columns ?? throw new InvalidOperationException($"blocks[{index}].columns are required."))
                .Select(column => new TableColumn(
                    MapSpans(column.HeaderSpans, column.Header, header),
                    column.WidthCm is > 0 ? column.WidthCm.Value * PointsPerCentimeter : null,
                    ParseAlignment(column.Align)))
                .ToArray();
            var source = block.Rows ?? throw new InvalidOperationException($"blocks[{index}].rows are required.");
            var rows = new TableRows(source.Count, rowIndex =>
            {
                // For every row of a long table: plain loops, here and in MapSpans.
                var cells = source[rowIndex];
                var spans = block.CellSpans is { } all && rowIndex < all.Count ? all[rowIndex] : null;
                var row = new IReadOnlyList<StyledText>[cells.Count];
                for (var i = 0; i < row.Length; i++)
                {
                    row[i] = MapSpans(spans is not null && i < spans.Count ? spans[i] : null, cells[i], body);
                }

                return row;
            });
            var borders = block.Borders?.ToLowerInvariant() switch
            {
                "rows" => TableBorders.Rows,
                "none" => TableBorders.None,
                _ => TableBorders.Grid
            };
            return new TableBlock(index, columns, rows, block.Zebra == true, block.HeaderRow != false, borders)
            {
                HeaderStyle = header,
                BodyStyle = body,
                HeaderColor = ParseColor(headerStyle.Color),
                HeaderBackground = ParseColor(headerStyle.Background),
                BodyColor = ParseColor(bodyStyle.Color),
                SplitRows = block.SplitRows == true,
                KeepWhole = block.KeepTogether == true,
                KeepWithNext = block.KeepWithNext == true,
            };
        }

        if (Is(block, DocumentBlockTypes.Image))
        {
            return new ImageBlock(
                index,
                block.ImagePath ?? throw new InvalidOperationException($"blocks[{index}].imagePath is required."),
                block.WidthCm is > 0 ? block.WidthCm.Value * PointsPerCentimeter : null,
                block.HeightCm is > 0 ? block.HeightCm.Value * PointsPerCentimeter : null,
                block.KeepAspectRatio ?? true,
                ParseAlignment(block.Alignment ?? styles.GetValueOrDefault("image")?.Alignment),
                MapPosition(block))
            {
                SpaceBefore = Points(ImageLook(block, styles).SpaceBeforeCm),
                SpaceAfter = ImageLook(block, styles).SpaceAfterCm is { } after ? Points(after) : LayoutEngine.ImageSpaceAfter,
                FloatsInSection = block.FloatInSection,
                DataPaths = block.DataPaths,
                Alt = block.AltText,
                Link = block.Link,
                KeepWithNext = block.KeepWithNext == true,
                Floats = block.Float
            };
        }

        if (Is(block, DocumentBlockTypes.Divider))
        {
            return MapDivider(index, DividerLook(block, styles), baseFontSize);
        }

        if (Is(block, DocumentBlockTypes.Spacer))
        {
            return new SpacerBlock(
                index,
                block.SpacingCm is > 0 ? block.SpacingCm.Value * PointsPerCentimeter : DefaultSpacerHeight);
        }

        if (Is(block, DocumentBlockTypes.PageBreak))
        {
            return new PageBreakBlock(index, block.Side);
        }

        if (Is(block, DocumentBlockTypes.Page))
        {
            return new PageBandsBlock(index, block.ShowHeader ?? true, block.ShowFooter ?? true, block.ShowPageNumber ?? true);
        }

        if (Is(block, DocumentBlockTypes.Code))
        {
            var code = ElementStyles.Code(baseFontSize, styles);
            return new CodeBlock(index, block.Text ?? string.Empty, code.FontSize!.Value, Points(code.SpaceAfterCm))
            {
                Segments = block.TextSegments,
                Family = code.FontName,
                Color = ParseColor(code.Color),
                SpaceBefore = Points(code.SpaceBeforeCm),
                KeepWhole = code.KeepTogether == true,
                KeepWithNext = code.KeepWithNext == true,
            };
        }

        if (Is(block, DocumentBlockTypes.Toc))
        {
            var paragraph = ElementStyles.Paragraph(block.Containers, baseFontSize, styles);
            return new TocBlock(
                index,
                block.TocEntries ?? [],
                new TextStyle(paragraph.FontSize!.Value, paragraph.Bold!.Value, paragraph.Italic!.Value, paragraph.FontName),
                Points(paragraph.SpaceAfterCm))
            {
                Color = ParseColor(paragraph.Color),
                LineHeight = paragraph.LineHeight ?? lineHeight,
            };
        }

        if (Is(block, DocumentBlockTypes.EmptyItem))
        {
            var item = ElementStyles.Paragraph(block.Containers, baseFontSize, styles);
            return new EmptyItemBlock(index, item.FontSize!.Value, Points(item.SpaceAfterCm));
        }

        throw new InvalidOperationException($"blocks[{index}].type '{block.Type}' is unsupported.");
    }

    // Plain text is one span; inline Markdown adds its bold and italic to the block's own.
    private static IReadOnlyList<StyledText> MapSpans(DocumentBlockSpec block, TextStyle style) =>
        MapSpans(block.Spans, block.Text, style);

    private static IReadOnlyList<StyledText> MapSpans(IReadOnlyList<DocumentSpanSpec>? spans, string? text, TextStyle style)
    {
        if (spans is null)
        {
            return [new StyledText(text ?? string.Empty, style.Face)];
        }

        var result = new StyledText[spans.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var span = spans[i];
            var face = new FontStyle(style.Bold || span.Bold, style.Italic || span.Italic, span.Code, span.Code ? null : style.Family);
            result[i] = new StyledText(span.Text, face, span.Link) { Segments = span.Segments, Superscript = span.Superscript };
        }

        return result;
    }

    private static FlowFrame? MapFlowFrame(DocumentBlockSpec block)
    {
        var padding = Math.Max(0, block.PaddingCm ?? 0) * PointsPerCentimeter;
        return block.LeftCm is null || block.TopCm is null
            ? block.Border == true || padding > 0 ? new FlowFrame(block.Border == true, padding) : null
            : null;
    }

    private static FramePosition? MapPosition(DocumentBlockSpec block)
    {
        if (block.LeftCm is not { } left || block.TopCm is not { } top)
        {
            return null;
        }

        return new FramePosition(
            left * PointsPerCentimeter,
            top * PointsPerCentimeter,
            block.WidthCm is > 0 ? block.WidthCm.Value * PointsPerCentimeter : null,
            block.HeightCm is > 0 ? block.HeightCm.Value * PointsPerCentimeter : null,
            block.Border == true,
            (block.PaddingCm ?? 0) * PointsPerCentimeter)
        {
            Pages = block.Pages switch
            {
                "all" => PageRepeat.All,
                "following" => PageRepeat.Following,
                _ => PageRepeat.This,
            }
        };
    }

    public static TextAlignment ParseAlignment(string? raw)
    {
        if (raw?.Equals("Center", StringComparison.OrdinalIgnoreCase) == true)
        {
            return TextAlignment.Center;
        }

        if (raw?.Equals("Right", StringComparison.OrdinalIgnoreCase) == true)
        {
            return TextAlignment.Right;
        }

        if (raw?.Equals("Justify", StringComparison.OrdinalIgnoreCase) == true)
        {
            return TextAlignment.Justify;
        }

        return TextAlignment.Left;
    }

    private static bool Is(DocumentBlockSpec block, string type)
    {
        return block.Type.Equals(type, StringComparison.OrdinalIgnoreCase);
    }
}
