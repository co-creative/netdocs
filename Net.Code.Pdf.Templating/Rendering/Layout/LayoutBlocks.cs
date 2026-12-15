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

internal readonly record struct TextStyle(double FontSize, bool Bold, bool Italic)
{
    public FontStyle Face => new(Bold, Italic);
}

/// <summary>An absolute position on the page (points from the top-left corner), outside the flow.</summary>
internal sealed record FramePosition(double Left, double Top, double? Width, double? Height, bool Border, double Padding);

/// <summary>
/// A block of the bound document with its defaults resolved and lengths in points: the typed input of the layout
/// engine. <see cref="Index"/> is the block's position in <see cref="DocumentTemplateSpec.Blocks"/>, for errors.
/// </summary>
internal abstract record LayoutBlock(int Index);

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
    FramePosition? Position) : LayoutBlock(Index);

internal sealed record TableColumn(string Header, double? Width, TextAlignment Alignment);

/// <summary>Cell borders: every cell framed, a rule under every row, or none.</summary>
internal enum TableBorders
{
    Grid,
    Rows,
    None
}

internal sealed record TableBlock(
    int Index,
    IReadOnlyList<TableColumn> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    bool Zebra,
    bool HeaderRow = true,
    TableBorders Borders = TableBorders.Grid) : LayoutBlock(Index);

internal sealed record ImageBlock(
    int Index,
    string ImagePath,
    double? Width,
    double? Height,
    bool KeepAspectRatio,
    TextAlignment Alignment,
    FramePosition? Position) : LayoutBlock(Index);

internal sealed record DividerBlock(int Index) : LayoutBlock(Index);

internal sealed record SpacerBlock(int Index, double Height) : LayoutBlock(Index);

internal sealed record PageBreakBlock(int Index) : LayoutBlock(Index);

/// <summary>Maps the string-typed <see cref="DocumentBlockSpec"/> onto typed layout blocks.</summary>
internal static class LayoutBlockMapper
{
    public const double PointsPerCentimeter = 72d / 2.54d;

    // Spacing after flow blocks, as with the previous (MigraDoc) renderer.
    public const double HeadingSpaceAfter = 0.25 * PointsPerCentimeter;
    public const double ParagraphSpaceAfter = 0.15 * PointsPerCentimeter;
    public const double DefaultSpacerHeight = 0.2 * PointsPerCentimeter;

    public static IReadOnlyList<LayoutBlock> Map(IReadOnlyList<DocumentBlockSpec> blocks, double baseFontSize)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        var result = new List<LayoutBlock>(blocks.Count);
        for (var index = 0; index < blocks.Count; index++)
        {
            result.Add(Map(blocks[index], index, baseFontSize));
        }

        return result;
    }

    private static LayoutBlock Map(DocumentBlockSpec block, int index, double baseFontSize)
    {
        if (Is(block, DocumentBlockTypes.Heading))
        {
            var size = block.FontSize ?? block.Level switch
            {
                2 => 14,
                3 => 12,
                _ => 18
            };
            var style = new TextStyle(size, block.Bold ?? true, block.Italic ?? false);
            return new TextBlock(
                index,
                MapSpans(block, style),
                style,
                ParseAlignment(block.Alignment),
                HeadingSpaceAfter,
                KeepTogether: true,
                MapPosition(block));
        }

        if (Is(block, DocumentBlockTypes.Paragraph))
        {
            var style = new TextStyle(block.FontSize ?? baseFontSize, block.Bold ?? false, block.Italic ?? false);
            return new TextBlock(
                index,
                MapSpans(block, style),
                style,
                ParseAlignment(block.Alignment),
                ParagraphSpaceAfter,
                KeepTogether: false,
                MapPosition(block));
        }

        if (Is(block, DocumentBlockTypes.Table))
        {
            var columns = (block.Columns ?? throw new InvalidOperationException($"blocks[{index}].columns are required."))
                .Select(column => new TableColumn(
                    column.Header ?? string.Empty,
                    column.WidthCm is > 0 ? column.WidthCm.Value * PointsPerCentimeter : null,
                    ParseAlignment(column.Align)))
                .ToArray();
            var rows = (block.Rows ?? throw new InvalidOperationException($"blocks[{index}].rows are required."))
                .Select(row => (IReadOnlyList<string>)row.ToArray())
                .ToArray();
            var borders = block.Borders?.ToLowerInvariant() switch
            {
                "rows" => TableBorders.Rows,
                "none" => TableBorders.None,
                _ => TableBorders.Grid
            };
            return new TableBlock(index, columns, rows, block.Zebra == true, block.HeaderRow != false, borders);
        }

        if (Is(block, DocumentBlockTypes.Image))
        {
            return new ImageBlock(
                index,
                block.ImagePath ?? throw new InvalidOperationException($"blocks[{index}].imagePath is required."),
                block.WidthCm is > 0 ? block.WidthCm.Value * PointsPerCentimeter : null,
                block.HeightCm is > 0 ? block.HeightCm.Value * PointsPerCentimeter : null,
                block.KeepAspectRatio ?? true,
                ParseAlignment(block.Alignment),
                MapPosition(block));
        }

        if (Is(block, DocumentBlockTypes.Divider))
        {
            return new DividerBlock(index);
        }

        if (Is(block, DocumentBlockTypes.Spacer))
        {
            return new SpacerBlock(
                index,
                block.SpacingCm is > 0 ? block.SpacingCm.Value * PointsPerCentimeter : DefaultSpacerHeight);
        }

        if (Is(block, DocumentBlockTypes.PageBreak))
        {
            return new PageBreakBlock(index);
        }

        throw new InvalidOperationException($"blocks[{index}].type '{block.Type}' is unsupported.");
    }

    // Plain text is one span; inline Markdown adds its bold and italic to the block's own.
    private static IReadOnlyList<StyledText> MapSpans(DocumentBlockSpec block, TextStyle style) =>
        block.Spans is { } spans
            ? spans.Select(span => new StyledText(
                span.Text,
                new FontStyle(style.Bold || span.Bold, style.Italic || span.Italic, span.Code),
                span.Link)).ToArray()
            : [new StyledText(block.Text ?? string.Empty, style.Face)];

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
            (block.PaddingCm ?? 0) * PointsPerCentimeter);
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
