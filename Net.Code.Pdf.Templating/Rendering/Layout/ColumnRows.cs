using System.Globalization;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The rows of columns: which blocks are next to each other, the width of each column, and the row that is being placed.
/// </summary>
internal sealed class ColumnRows(LayoutContext layout)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly PageFootnotes _notes = layout.Notes;

    // The rows by their first and by their last block.
    private readonly Dictionary<int, ColumnsRow> _rows = [];
    private readonly Dictionary<int, ColumnsRow> _rowEnds = [];

    /// <summary>The row being placed on its page; null outside columns.</summary>
    public ColumnsRow? Open { get; private set; }

    /// <summary>The row whose first block has this index, if any.</summary>
    public ColumnsRow? StartingAt(int index) => _rows.GetValueOrDefault(index);

    /// <summary>The padding of the boxed quotes around a block; not of those in its column, which count in the column's height.</summary>
    public static double PaddingOf(LayoutBlock block) =>
        block.Containers.TakeWhile(container => container.Kind != DocumentContainerKind.Column).Sum(container => container.Box?.Padding ?? 0);

    private static LayoutContainer? ColumnOf(LayoutBlock block) =>
        block.Containers.FirstOrDefault(container => container.Kind == DocumentContainerKind.Column);

    // The padding of the boxed quotes inside a block's column: at its top and bottom, part of the column's height.
    private static double PaddingInColumn(LayoutBlock block) =>
        block.Containers.SkipWhile(container => container.Kind != DocumentContainerKind.Column).Sum(container => container.Box?.Padding ?? 0);

    /// <summary>Finds the rows of columns and gives every column its place in the text width, before any block is added.</summary>
    public void Find(IReadOnlyList<LayoutBlock> blocks)
    {
        for (var start = 0; start < blocks.Count;)
        {
            if (ColumnOf(blocks[start])?.Column?.Columns is not { } row)
            {
                start++;
                continue;
            }

            var parts = new List<(int Start, int End)>();
            var end = start;
            while (end < blocks.Count && ColumnOf(blocks[end]) is { } column && ReferenceEquals(column.Column!.Columns, row))
            {
                var first = end;
                while (end < blocks.Count && ReferenceEquals(ColumnOf(blocks[end]), column))
                {
                    end++;
                }

                parts.Add((first, end));
                PlaceColumn(column, row, start);
            }

            var columns = new ColumnsRow(
                start,
                end,
                row.Alignment,
                parts,
                parts.Max(part => BlockMeasurer.SpaceBeforeOf(blocks[part.Start]) - PaddingInColumn(blocks[part.Start])),
                parts.Max(part => BlockMeasurer.SpaceAfterOf(blocks[part.End - 1]) - PaddingInColumn(blocks[part.End - 1])));
            _rows[start] = columns;
            _rowEnds[end - 1] = columns;
            start = end;
        }
    }

    private void PlaceColumn(LayoutContainer column, DocumentColumnsSpec row, int index)
    {
        var set = row.Columns.Sum(other => other.WidthCm ?? 0) * Cm;
        var gaps = (row.Columns.Count - 1) * row.GapCm * Cm;
        var shares = row.Columns.Count(other => other.WidthCm is null);
        if (set + gaps + (shares * MinimumContentWidth) > _flow.Body.Width + Tolerance)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"blocks[{index}] is in {row.Columns.Count} columns that don't fit next to each other: ") +
                string.Create(CultureInfo.InvariantCulture, $"their widths and gaps take {(set + gaps) / Cm:0.##} cm of the {_flow.Body.Width / Cm:0.##} cm body width") +
                (shares > 0 ? string.Create(CultureInfo.InvariantCulture, $", and a column needs at least {MinimumContentWidth / Cm:0.##} cm.") : "."));
        }

        var share = shares == 0 ? 0 : (_flow.Body.Width - set - gaps) / shares;
        var start = 0d;
        foreach (var other in row.Columns)
        {
            var width = other.WidthCm * Cm ?? share;
            if (ReferenceEquals(other, column.Column))
            {
                column.Indent = start;
                column.RightIndent = Math.Max(0, _flow.Body.Width - start - width);
                return;
            }

            start += width + (row.GapCm * Cm);
        }
    }

    /// <summary>The space before the block at an index, or before the row that starts there.</summary>
    public double SpaceBeforeAt(IReadOnlyList<LayoutBlock> blocks, int index) =>
        _rows.TryGetValue(index, out var row) ? row.SpaceBefore : BlockMeasurer.SpaceBeforeOf(blocks[index]);

    /// <summary>The space after the block at an index, or after the row that ends there.</summary>
    public double SpaceAfterAt(IReadOnlyList<LayoutBlock> blocks, int index) =>
        _rowEnds.TryGetValue(index, out var row) ? row.SpaceAfter : BlockMeasurer.SpaceAfterOf(blocks[index]);

    /// <summary>Measures the columns of a row, once.</summary>
    public ColumnsRow Measure(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks)
    {
        if (row.MeasuredHeight is not null)
        {
            return row;
        }

        for (var column = 0; column < row.Parts.Count; column++)
        {
            var (start, end) = row.Parts[column];
            var height = PaddingInColumn(blocks[start]) + PaddingInColumn(blocks[end - 1]);
            for (var i = start; i < end; i++)
            {
                if (blocks[i] is TextBlock { Position: not null } or ImageBlock { Position: not null })
                {
                    continue;
                }

                _measurer.Line = blocks[i].Line;
                height += (i > start ? BlockMeasurer.SpaceBeforeOf(blocks[i]) : 0) + _measurer.HeightOf(blocks[i], _measurer.AreaOf(blocks[i]).Width, row.Lines) + (i < end - 1 ? BlockMeasurer.SpaceAfterOf(blocks[i]) : 0);
            }

            row.Heights[column] = height;
        }

        row.MeasuredHeight = row.Heights.Max();
        return row;
    }

    /// <summary>
    /// Starts a row of columns on a page that has room for all of it. One taller than a page isn't a row: its columns
    /// follow each other, each in its own width.
    /// </summary>
    public void Start(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks, int index, KeepRules keep)
    {
        var padding = _flow.BoxPadding;
        _flow.BoxPadding = PaddingOf(blocks[index]);
        Measure(row, blocks);
        var notes = _notes.HeightOf(row.Lines);
        keep.KeepGroupTogether(blocks, index);
        _measurer.Line = blocks[index].Line;
        if (!_flow.FitsOnAPage(row.Height, notes))
        {
            _flow.BoxPadding = padding;
            _flow.AddSpaceBefore(BlockMeasurer.SpaceBeforeOf(blocks[index]));
            _canvas.Overflow(
                new LayoutBox(_flow.Body.Left, _flow.Cursor, _flow.Body.Width, Math.Max(0, _flow.Bottom - _flow.Cursor)),
                null,
                "The columns don't fit on a page next to each other, so they follow each other.");
            return;
        }

        if (!_flow.AtPageTop && _flow.Fits(row.SpaceBefore + row.Height, notes))
        {
            _flow.Advance(row.SpaceBefore);
        }
        else if (!_flow.PageIsEmpty)
        {
            _flow.NewPage(PageBreakCause.Content);
            _flow.EnsureRoom(row.Height, notes);
        }

        if (_flow.AtPageTop)
        {
            _flow.StartContent();
        }

        _flow.BoxPadding = padding;
        row.Top = _flow.Cursor;
        Open = row;
        StartBlock(row, blocks, index);
    }

    /// <summary>Before a block of the row: a column's first goes to the top of the column, another below the one before it.</summary>
    public void StartBlock(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        for (var column = 0; column < row.Parts.Count; column++)
        {
            if (row.Parts[column].Start == index)
            {
                var room = row.Height - row.Heights[column];
                _flow.MoveTo(row.Top + PaddingInColumn(blocks[index]) + (row.Alignment switch
                {
                    "middle" => room / 2,
                    "bottom" => room,
                    _ => 0,
                }));
                return;
            }
        }

        _flow.Advance(BlockMeasurer.SpaceBeforeOf(blocks[index]));
    }

    /// <summary>Ends the row: what follows goes below its highest column.</summary>
    public void End(ColumnsRow row)
    {
        Open = null;
        _flow.MoveWithinPage(row.Top + row.Height + row.SpaceAfter);
    }

    /// <summary>A row of columns: the blocks from <see cref="Start"/> to <see cref="End"/> (exclusive), column by column.</summary>
    public sealed class ColumnsRow(int start, int end, string alignment, IReadOnlyList<(int Start, int End)> parts, double spaceBefore, double spaceAfter)
    {
        public int Start { get; } = start;

        public int End { get; } = end;

        public string Alignment { get; } = alignment;

        /// <summary>The columns that have blocks.</summary>
        public IReadOnlyList<(int Start, int End)> Parts { get; } = parts;

        /// <summary>The largest space before a column's first block; the columns start below it.</summary>
        public double SpaceBefore { get; } = spaceBefore;

        /// <summary>The largest space after a column's last block, below the highest column.</summary>
        public double SpaceAfter { get; } = spaceAfter;

        /// <summary>The height of each column, once measured.</summary>
        public double[] Heights { get; } = new double[parts.Count];

        public double? MeasuredHeight { get; set; }

        public double Height => MeasuredHeight ?? 0;

        public List<TextLine> Lines { get; } = [];

        /// <summary>Where the row starts on its page.</summary>
        public double Top { get; set; }
    }
}
