using System.Globalization;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Measures blocks before they are placed: their frame in the body, lines, rows and heights. It knows nothing of pages, so
/// measuring a block never changes the layout.
/// </summary>
internal sealed class BlockMeasurer(
    ILayoutResources resources,
    FlowArea body,
    double baseFontSize,
    string? hyphenate,
    CultureInfo culture,
    bool evenSpacing = false)
{
    private readonly Func<FontStyle, IFontMetrics> _fonts = resources.GetFont;
    private readonly TextLayouter.Workspace _workspace = new();

    /// <summary>
    /// The template line of the block being measured, for the message of a missing glyph: a heading measures the blocks it
    /// stays with as well.
    /// </summary>
    public int Line { get; set; }

    /// <summary>The place of a flow block inside its lists and quotes.</summary>
    public FlowArea AreaOf(LayoutBlock block)
    {
        var indent = block.Indent + block.RightIndent;
        if (indent <= 0)
        {
            return body;
        }

        if (body.Width - indent < MinimumContentWidth - Tolerance)
        {
            throw new InvalidOperationException(
                $"blocks[{block.Index}] is indented {indent / Cm:0.##} cm by its lists, quotes and columns, which leaves less " +
                $"than {MinimumContentWidth / Cm:0.##} cm of the {body.Width / Cm:0.##} cm body width for its content.");
        }

        return body.Indent(block.Indent, block.RightIndent);
    }

    public (IReadOnlyList<TextLine> Lines, LineMetrics Metrics) MeasureText(TextBlock block, double width)
    {
        var lines = TextLayouter.Layout(block.Spans, _fonts, block.Style.FontSize, width, block.Alignment, block.FirstLineIndent, Fallbacks, HyphenatorOf(block), block.EvenSpacing ?? evenSpacing, _workspace);
        return (lines, LineMetrics.Of(block, resources));
    }

    // The height of a flow block without the space around it. Adds its lines to kept.
    public double HeightOf(LayoutBlock block, double width, List<TextLine> kept)
    {
        switch (block)
        {
            case TextBlock text:
                {
                    var (lines, metrics) = MeasureText(text, Math.Max(1, width - (2 * text.FramePadding)));
                    kept.AddRange(lines);
                    return (2 * text.FramePadding) + (lines.Count * metrics.LineHeight);
                }
            case TableBlock table:
                {
                    var height = 0d;
                    var widths = ResolveColumnWidths(table.Columns, width);
                    IEnumerable<RowLayout> rows = table.Rows.Select(row => LayoutRow(row, table.Columns, widths, BodyText(table), BodyRowVerticalPadding));
                    if (table.HeaderRow)
                    {
                        rows = rows.Prepend(LayoutRow([.. table.Columns.Select(column => column.Header)], table.Columns, widths, HeaderText(table), HeaderRowVerticalPadding));
                    }

                    foreach (var row in rows)
                    {
                        kept.AddRange(row.Lines);
                        height += row.Height;
                    }

                    return height;
                }
            case ImageBlock image:
                return ResolveFlowImageSize(image, width).Height;
            case CodeBlock code:
                return (2 * CodePadding) + (CodeLines(code, width).Count * resources.GetFont(CodeFace(code)).LineHeight(code.FontSize));
            case EmptyItemBlock empty:
                return resources.GetFont(FontStyle.Regular).LineHeight(empty.FontSize);
            case DividerBlock { Ornament: { } ornament }:
                return HeightOf(ornament, width, kept);
            case DividerBlock divider:
                return divider.Thickness;
            case SpacerBlock spacer:
                return spacer.Height;
            default:
                return 0;
        }
    }

    // Positioned blocks don't move the cursor, and a page break starts a page anyway.
    public static double SpaceBeforeOf(LayoutBlock block) =>
        block is PageBreakBlock or PageBandsBlock or TextBlock { Position: not null } or ImageBlock { Position: not null } ? 0 : block.SpaceBefore;

    public static double SpaceAfterOf(LayoutBlock block) => block.SpaceAfterQuote + block switch
    {
        TextBlock text => text.SpaceAfter,
        CodeBlock code => code.SpaceAfter,
        EmptyItemBlock empty => empty.SpaceAfter,
        TableBlock => TableSpaceAfter,
        ImageBlock image => image.KeepWithCaption ? ImageSpaceAfter : image.SpaceAfter,
        DividerBlock divider => divider.SpaceAfter,
        _ => 0
    };

    // The row's lines share one height and ascent: the largest over the row's face and the faces its cells use.
    public RowLayout LayoutRow(
        IReadOnlyList<StyledText>[] values,
        IReadOnlyList<TableColumn> columns,
        IReadOnlyList<double> widths,
        TextStyle text,
        double verticalPadding)
    {
        var cells = new IReadOnlyList<TextLine>[columns.Count];
        var maxLines = 1;

        for (var column = 0; column < columns.Count; column++)
        {
            var value = column < values.Length ? values[column] : [];
            var cellWidth = Math.Max(1, widths[column] - (2 * CellHorizontalPadding));
            cells[column] = TextLayouter.Layout(value, _fonts, text.FontSize, cellWidth, columns[column].Alignment, fallback: Fallbacks, workspace: _workspace);
            maxLines = Math.Max(maxLines, cells[column].Count);
        }

        var metrics = LineMetrics.Of(values, text.Face, text.FontSize, resources);
        var height = (maxLines * metrics.LineHeight) + (2 * verticalPadding);
        return new RowLayout(cells, metrics, height, verticalPadding);
    }

    // A table's header row (when shown) and first row, or the lines a split one starts with: what has to fit before the
    // table starts on a page of contentHeight. Adds their lines to kept.
    public double MeasureTableStart(TableBlock table, double width, double contentHeight, List<TextLine> kept)
    {
        double Start(RowLayout row)
        {
            kept.AddRange(row.Lines);
            return row.Height;
        }

        var widths = ResolveColumnWidths(table.Columns, width);
        var header = table.HeaderRow
            ? Start(LayoutRow(
                table.Columns.Select(column => column.Header).ToArray(),
                table.Columns,
                widths,
                HeaderText(table),
                HeaderRowVerticalPadding))
            : 0;
        var firstRow = table.Rows.Count != 0
            ? Start(LayoutRow(table.Rows[0], table.Columns, widths, BodyText(table), BodyRowVerticalPadding) is var first && first.Splits(table, contentHeight - header)
                ? first.Part(0, LinesPerPage)
                : first)
            : 0;
        return header + firstRow;
    }

    public List<(string Text, double Width, IReadOnlyList<SourceSegment> Segments)> CodeLines(CodeBlock block, double width)
    {
        var face = CodeFace(block);
        var code = TextLayouter.Compose([new StyledText(block.Text, face) { Segments = block.Segments }], resources.GetFont, Fallbacks)[0];
        return BreakCodeLines(code.Text, code.Segments, line => ShapeCode(face, line), block.FontSize, Math.Max(1, width - (2 * CodePadding)));
    }

    // The lines of a code block with their widths and segments: one per source line (at least one; \r\n, \r and \n
    // all end a line), each broken where the next character no longer fits (a line keeps at least one character).
    private static List<(string Text, double Width, IReadOnlyList<SourceSegment> Segments)> BreakCodeLines(
        string text,
        IReadOnlyList<SourceSegment> segments,
        Func<string, List<ShapedGlyph>> shape,
        double fontSize,
        double width)
    {
        var lines = new List<(string, double, IReadOnlyList<SourceSegment>)>();
        var line = new System.Text.StringBuilder();
        var pieces = new List<(int Length, IReadOnlyList<SourceSegment> Segments)>();

        // A bound value may hold Windows or old Mac line breaks: each starts a line, never a printed character.
        var normalized = text.ReplaceLineEndings("\n");
        if (segments.Count != 0)
        {
            var (rewritten, rewrittenSegments) = SourceSegments.Rewrite(text, segments, static (text, index) => text[index] switch
            {
                '\r' when index + 1 < text.Length && text[index + 1] == '\n' => string.Empty,
                '\r' or '\u0085' or '\u2028' or '\u2029' or '\f' => "\n",
                var c => c.ToString()
            });
            segments = rewritten == normalized ? rewrittenSegments : [];
        }

        var start = 0;
        foreach (var source in normalized.Split('\n'))
        {
            var lineWidth = 0d;
            var index = 0;
            var position = start;
            var glyphs = shape(ExpandTabs(source));
            foreach (var rune in source.EnumerateRunes())
            {
                var path = segments.Count == 0 ? null : SourceSegments.PathAt(segments, position);
                position += rune.Utf16SequenceLength;
                var piece = rune.Value == '\t' ? new string(' ', CodeTabSize - (index % CodeTabSize)) : rune.ToString();
                foreach (var character in piece.EnumerateRunes())
                {
                    var advance = (glyphs[index].Advance + (index == 0 ? 0 : glyphs[index - 1].Kerning)) * fontSize;
                    if (line.Length != 0 && lineWidth + advance > width + Tolerance)
                    {
                        lines.Add((line.ToString(), lineWidth, SourceSegments.Concat(pieces)));
                        line.Clear();
                        pieces.Clear();
                        lineWidth = 0;
                        advance = glyphs[index].Advance * fontSize;
                    }

                    line.Append(character.ToString());
                    pieces.Add((character.Utf16SequenceLength, path is null ? [] : [new SourceSegment(0, character.Utf16SequenceLength, path)]));
                    lineWidth += advance;
                    index++;
                }
            }

            lines.Add((line.ToString(), lineWidth, SourceSegments.Concat(pieces)));
            line.Clear();
            pieces.Clear();
            start += source.Length + 1;
        }

        return lines;
    }

    // A flow image's size, narrowed to the body width.
    public (double Width, double Height) ResolveFlowImageSize(ImageBlock block, double frameWidth)
    {
        var info = resources.GetImage(block.ImagePath);
        var (width, height) = ResolveImageSize(block.Width, block.Height, block.KeepAspectRatio, info.NaturalWidth, info.NaturalHeight);

        if (width > frameWidth)
        {
            height = block.KeepAspectRatio ? height * frameWidth / width : height;
            width = frameWidth;
        }

        return (width, height);
    }

    // The room an image's caption needs below the image: the gap and the caption's lines.
    public Room CaptionHeight(TextBlock caption)
    {
        var (lines, metrics) = MeasureText(caption, AreaOf(caption).Width);
        return new Room(ImageSpaceAfter + caption.SpaceBefore + (lines.Count * metrics.LineHeight), lines);
    }

    // A header, footer or page number text: centred in the body font, at the band size.
    public IReadOnlyList<TextLine> BandLayout(string text) =>
        TextLayouter.Layout([new StyledText(text, FontStyle.Regular)], resources.GetFont, BandFontSize, body.Width, TextAlignment.Center, fallback: Fallbacks);

    // A text in one face as runs by face; a text its face writes keeps its width as measured by the caller.
    public IReadOnlyList<(StyledText Piece, double Offset, double Width)> Faced(StyledText text, double fontSize, double width)
    {
        var runs = TextLayouter.Runs(text, resources, fontSize);
        return runs.Count == 1 && runs[0].Piece == text ? [(text, 0, width)] : runs;
    }

    private static string ExpandTabs(string line)
    {
        if (!line.Contains('\t', StringComparison.Ordinal))
        {
            return line;
        }

        var expanded = new System.Text.StringBuilder();
        var column = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var count = rune.Value == '\t' ? CodeTabSize - (column % CodeTabSize) : 1;
            expanded.Append(rune.Value == '\t' ? new string(' ', count) : rune.ToString());
            column += count;
        }

        return expanded.ToString();
    }

    // The glyphs of a code line, each in the face it is set in (its own, or a fallback's). Code is broken anywhere, so it
    // is shaped without ligatures: one glyph per character.
    private List<ShapedGlyph> ShapeCode(FontStyle face, string line)
    {
        var glyphs = new List<ShapedGlyph>(line.Length);
        foreach (var (piece, _, _) in TextLayouter.Runs(new StyledText(line, face), resources, 1))
        {
            resources.GetFont(piece.Style).Shape(piece.Text, glyphs);
        }

        return glyphs;
    }

    private Hyphenator? HyphenatorOf(TextBlock block) =>
        HyphenationLanguages.For(block.Hyphenate, block.HeadingLevel > 0, hyphenate, culture);

    // The fallback lookup for TextLayouter: null without fallback fonts, so text is never split.
    public Func<FontStyle, int, FontStyle?>? Fallbacks { get; } = resources.HasFallbacks ? resources.Fallback : null;

    // The baseline of a block's first line when it isn't text (an image, a divider, a table row).
    public double MarkerBaseline(double top) => top + (resources.GetFont(FontStyle.Regular).Ascent * baseFontSize);

    private static FontStyle CodeStyle => new(Bold: false, Italic: false, Code: true);

    public static FontStyle CodeFace(CodeBlock block) => block.Family is null ? CodeStyle : new FontStyle(false, false, Family: block.Family);

    public TextStyle HeaderText(TableBlock table) => table.HeaderStyle ?? new TextStyle(baseFontSize, Bold: true, Italic: false);

    public TextStyle BodyText(TableBlock table) => table.BodyStyle ?? new TextStyle(baseFontSize, Bold: false, Italic: false);

    // The data path of the first placeholder text in lines, if any.
    public static string? FirstPath(IReadOnlyList<TextLine> lines) =>
        lines.SelectMany(line => line.Segments).SelectMany(segment => segment.Sources).Select(source => source.DataPath).FirstOrDefault();
}

/// <summary>Room blocks need below the cursor: a height, and the lines in it, whose notes need room too.</summary>
internal readonly record struct Room(double Height, IReadOnlyList<TextLine> Lines);

/// <summary>A table row broken into lines, cell by cell.</summary>
internal sealed record RowLayout(IReadOnlyList<IReadOnlyList<TextLine>> Cells, LineMetrics Metrics, double Height, double VerticalPadding)
{
    /// <summary>The lines of the highest cell; a row without text has the height of one.</summary>
    public int LineCount { get; } = MostLines(Cells);

    /// <summary>
    /// Whether the row goes on over the pages: it is higher than a page has room for, or its table lets rows split and it
    /// has more lines than those that stay together.
    /// </summary>
    public bool Splits(TableBlock table, double pageRoom) =>
        LineCount > 1 && (Height > pageRoom + Tolerance || (table.SplitRows && LineCount > WholeLines));

    /// <summary>The height of <paramref name="lines"/> lines of the row on a page.</summary>
    public double HeightOf(int lines) => (lines * Metrics.LineHeight) + (2 * VerticalPadding);

    /// <summary>The row's lines from <paramref name="first"/> on, at most <paramref name="count"/>, in every cell.</summary>
    public RowLayout Part(int first, int count) =>
        new([.. Cells.Select(cell => cell.Skip(first).Take(count).ToArray())], Metrics, HeightOf(Math.Min(count, LineCount - first)), VerticalPadding);

    public IEnumerable<TextLine> Lines { get; } = Cells.SelectMany(cell => cell);

    private static int MostLines(IReadOnlyList<IReadOnlyList<TextLine>> cells)
    {
        var most = 1;
        for (var i = 0; i < cells.Count; i++)
        {
            most = Math.Max(most, cells[i].Count);
        }

        return most;
    }
}
