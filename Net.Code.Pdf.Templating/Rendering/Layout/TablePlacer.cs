using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Tables: row by row over the pages, with the header row at the top of every part. A row that fits on a page stays whole,
/// unless the table lets its rows split.
/// </summary>
internal sealed class TablePlacer(LayoutContext layout)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly PageFootnotes _notes = layout.Notes;
    private readonly RgbColor _textColor = layout.TextColor;
    private readonly RgbColor _accent = layout.Accent;

    /// <summary>Adds a table; <paramref name="next"/> is the room the block after it needs, when the two stay together.</summary>
    public void Add(TableBlock table, Room? next)
    {
        var widths = ResolveColumnWidths(table.Columns, _flow.Area.Width);

        RowLayout? header = null;
        if (table.HeaderRow)
        {
            header = _measurer.LayoutRow(
                table.Columns.Select(column => column.Header).ToArray(),
                table.Columns,
                widths,
                _measurer.HeaderText(table),
                HeaderRowVerticalPadding);
            if (header.Height > _flow.ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"Table blocks[{table.Index}] header row is {header.Height / Cm:0.##} cm tall and does not fit on " +
                    $"a page ({_flow.ContentHeight / Cm:0.##} cm available).");
            }
        }

        var headerHeight = header?.Height ?? 0;
        var available = _flow.ContentHeight - headerHeight;
        var rowCount = table.Rows.Count;

        // Laid out one by one, when it is their turn: only what is placed stays in memory.
        var current = (Index: -1, Row: (RowLayout?)null);

        // The header row starts every page part of the table and must be followed by at least one row.
        var splits = rowCount != 0 && Row(0).Splits(table, available);
        var firstRow = rowCount == 0 ? null : splits ? Row(0).Part(0, LinesPerPage) : Row(0);
        var firstRowHeight = firstRow?.Height ?? 0;
        var startLines = (header?.Lines ?? []).Concat(firstRow?.Lines ?? []).ToArray();
        var startHeight = headerHeight + firstRowHeight;
        if (rowCount <= 1 && !splits && next is { } start && _flow.FitsOnAPage(startHeight + TableSpaceAfter + start.Height, _notes.HeightOf(startLines.Concat(start.Lines))))
        {
            startHeight += TableSpaceAfter + start.Height;
            startLines = [.. startLines, .. start.Lines];
        }

        _flow.EnsureRoom(startHeight, _notes.HeightOf(startLines));
        var partOnEmptyPage = _flow.PageIsEmpty;

        // The report lists the table's part on each page, then its rows. In the structure the header row is the
        // table's head; repeated on a later page it is page furniture. Without body rows (an empty rowsFrom) the
        // header row sits in the table itself: PDF/UA allows no THead without a TBody.
        var tableOrigin = _canvas.Origin;
        var tableNode = _canvas.Node;
        StructureNode? body = null;
        var tablePart = _canvas.Part();
        var partStart = true;
        var rowsOnPage = 0;
        var headerLinks = new RepeatedLinks(content: null);
        if (header is not null)
        {
            _notes.Add(header.Lines, _flow.Cursor + header.Height + firstRowHeight, _flow.BoxPadding);
            var head = tableNode is null ? null : rowCount > 0 ? new StructureNode(StructureRole.THead, tableNode) : tableNode;
            _canvas.PlaceOriginal(headerLinks, () => PlaceHeader(header, head));
            partStart = false;
        }

        for (var rowIndex = 0; rowIndex < rowCount; rowIndex++)
        {
            var row = Row(rowIndex);
            if (row.Splits(table, available))
            {
                PlaceSplitRow(row, rowIndex);
                continue;
            }

            // A row moves with the notes it refers to; alone on its page it stays, and its notes may be split.
            var notes = _notes.HeightOf(row.Lines);

            // The last row moves along with the start of the block after a table that stays with it.
            var movesAlong = rowIndex > 0 && rowIndex == rowCount - 1 && next is { } following &&
                _notes.HeightOf(row.Lines.Concat(following.Lines)) is var allNotes &&
                row.Height + TableSpaceAfter + following.Height is var together &&
                !_flow.Fits(together, allNotes) && _flow.FitsOnAPage(headerHeight + together, allNotes);
            if (!(partOnEmptyPage && rowsOnPage == 0) && (movesAlong || !_flow.Fits(row.Height, notes)))
            {
                StartNextPage(row.Height, notes);
            }

            PlaceBodyRow(row, rowIndex, structureRow: null);
        }

        _canvas.Begin(tableOrigin);
        _canvas.Node = tableNode;
        _flow.Advance(TableSpaceAfter);

        RowLayout Row(int rowIndex)
        {
            if (current.Index != rowIndex || current.Row is null)
            {
                var row = _measurer.LayoutRow(table.Rows[rowIndex], table.Columns, widths, _measurer.BodyText(table), BodyRowVerticalPadding);
                if (row.HeightOf(1) > available + Tolerance)
                {
                    var below = header is null ? string.Empty : " below the header row";
                    throw new InvalidOperationException(
                        $"Table blocks[{table.Index}] row {rowIndex + 1} has lines {row.HeightOf(1) / Cm:0.##} cm tall; a line does not " +
                        $"fit on a page{below} ({available / Cm:0.##} cm available).");
                }

                current = (rowIndex, row);
            }

            return current.Row!;
        }

        // The table goes on at the top of the next page, below its header row.
        void StartNextPage(double height, double notes)
        {
            _canvas.Begin(tableOrigin);
            _canvas.Node = tableNode;
            _flow.NewPage(PageBreakCause.Content);
            _flow.EnsureRoom(headerHeight + height, notes);
            partOnEmptyPage = _flow.PageIsEmpty;
            rowsOnPage = 0;
            tablePart = _canvas.Part();
            partStart = true;
            if (header is not null)
            {
                _canvas.AddEvent(new LayoutEvent(
                    LayoutEventType.HeaderRepeated,
                    _canvas.CurrentPage + 1,
                    new LayoutBox(_flow.Area.LeftOf(0, widths.Sum()), _flow.Cursor, widths.Sum(), header.Height),
                    tableOrigin.Line,
                    dataPath: null,
                    "The table's header row is repeated at the top of the page."));
                _notes.Repeat(header.Lines);
                _canvas.PlaceCopy(headerLinks, () => PlaceHeader(header, group: null));
                partStart = false;
            }
        }

        void PlaceHeader(RowLayout row, StructureNode? group) =>
            PlaceRow(table, row, widths, _measurer.HeaderText(table), table.HeaderBackground ?? _accent, table.HeaderColor ?? RgbColor.White, table.HeaderColor ?? RgbColor.White, HeaderRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex: null, group);

        void PlaceBodyRow(RowLayout row, int rowIndex, StructureNode? structureRow)
        {
            _notes.Add(row.Lines, _flow.Cursor + row.Height, _flow.BoxPadding);
            rowsOnPage++;
            RgbColor? fill = table.Zebra && rowIndex % 2 == 1 ? ZebraColor : null;
            if (tableNode is not null)
            {
                body ??= new StructureNode(StructureRole.TBody, tableNode);
            }

            PlaceRow(table, row, widths, _measurer.BodyText(table), fill, table.BodyColor ?? _textColor, _accent, BodyRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex, body, structureRow);
            partStart = false;
        }

        // Part by part, as a paragraph: the lines that fit on the page with their notes, at least two of them here and on
        // the next page where there is room. The parts are one row in the structure.
        void PlaceSplitRow(RowLayout row, int rowIndex)
        {
            if (tableNode is not null)
            {
                body ??= new StructureNode(StructureRole.TBody, tableNode);
            }

            var structureRow = body is null ? null : new StructureNode(StructureRole.TR, body);
            var placed = 0;
            while (true)
            {
                var rest = row.LineCount - placed;
                var fitting = 0;
                while (fitting < rest && _flow.Fits(row.HeightOf(fitting + 1), _notes.HeightOf(row.Part(placed, fitting + 1).Lines)))
                {
                    fitting++;
                }

                var count = fitting == rest ? rest : Math.Min(fitting, rest - LinesPerPage);
                if (fitting == rest && rowIndex == rowCount - 1 && next is { } following && rest >= 2 * LinesPerPage)
                {
                    // The block that stays with the table doesn't start on this page: the row's last lines go along, if that helps.
                    var tail = row.Part(row.LineCount - LinesPerPage, LinesPerPage);
                    if (!_flow.Fits(row.HeightOf(rest) + TableSpaceAfter + following.Height, _notes.HeightOf(row.Part(placed, rest).Lines.Concat(following.Lines))) &&
                        _flow.FitsOnAPage(headerHeight + tail.Height + TableSpaceAfter + following.Height, _notes.HeightOf(tail.Lines.Concat(following.Lines))))
                    {
                        count = rest - LinesPerPage;
                    }
                }

                if (count < Math.Min(LinesPerPage, rest))
                {
                    // An empty page takes at least one line; moving on would give no more room.
                    count = partOnEmptyPage && rowsOnPage == 0 ? Math.Max(1, Math.Min(fitting, rest)) : 0;
                }

                if (count > 0)
                {
                    PlaceBodyRow(row.Part(placed, count), rowIndex, structureRow);
                    placed += count;
                    if (placed == row.LineCount)
                    {
                        return;
                    }
                }

                var start = row.Part(placed, LinesPerPage);
                StartNextPage(start.Height, _notes.HeightOf(start.Lines));
            }
        }
    }

    private void PlaceRow(
        TableBlock table,
        RowLayout row,
        IReadOnlyList<double> widths,
        TextStyle text,
        RgbColor? fill,
        RgbColor textColor,
        RgbColor linkColor,
        double verticalPadding,
        TableBorders borders,
        bool firstOnPage,
        PartBuilder? tablePart,
        int? rowIndex,
        StructureNode? group,
        StructureNode? structureRow = null)
    {
        // The row's element in its group (head or body), a cell element per column; none for a repeated header. The parts
        // of a split row share theirs.
        var tableNode = _canvas.Node;
        structureRow ??= group is null ? null : new StructureNode(StructureRole.TR, group);
        var structureCells = structureRow?.Kids.OfType<StructureNode>().ToArray() ?? [];
        _canvas.Node = null;
        var tableWidth = widths.Sum();
        var left = _flow.Area.LeftOf(0, tableWidth);
        var tableLine = _canvas.Origin.Line;
        _canvas.Begin(new Origin(LayoutBlockKind.TableRow, tableLine, [], rowIndex));
        tablePart?.Extend(left + _canvas.ShiftOf(_canvas.CurrentPage), _flow.Cursor, tableWidth, row.Height);
        _canvas.Extend(left, _flow.Cursor, tableWidth, row.Height);
        if (fill is { } fillColor)
        {
            // Below the previous row's rule, which is centred on this row's top edge and already drawn; the rule of
            // a first row is drawn after its fill.
            var inset = borders == TableBorders.Rows && !firstOnPage ? TableBorderWidth / 2 : 0;
            _canvas.Emit(new RectangleItem(left, _flow.Cursor + inset, tableWidth, row.Height - inset, fillColor, null, 0));
        }

        if (borders == TableBorders.Rows)
        {
            // A rule above the first row of every page part and under every row.
            if (firstOnPage)
            {
                _canvas.Emit(new LineItem(left, _flow.Cursor, left + tableWidth, _flow.Cursor, TableBorderWidth, RgbColor.Black));
            }

            var bottom = _flow.Cursor + row.Height;
            _canvas.Emit(new LineItem(left, bottom, left + tableWidth, bottom, TableBorderWidth, RgbColor.Black));
        }

        var cells = _flow.Area;
        for (var column = 0; column < widths.Count; column++)
        {
            _canvas.Node = structureRow is null ? null
                : column < structureCells.Length ? structureCells[column]
                : new StructureNode(rowIndex is null ? StructureRole.TH : StructureRole.TD, structureRow);
            _canvas.OpenLink = null;
            var x = cells.LeftOf(0, widths[column]);
            var lines = row.Cells[column];
            for (var i = 0; i < lines.Count; i++)
            {
                var top = _flow.Cursor + verticalPadding + (i * row.Metrics.LineHeight);
                _canvas.PlaceLine(lines[i], row.Metrics, text.Face, text.FontSize, x + CellHorizontalPadding, top, textColor, linkColor);
                if (lines[i].Overflow)
                {
                    _canvas.Overflow(
                        new LayoutBox(x, _flow.Cursor, widths[column], row.Height),
                        lines[i].OverflowPath,
                        "A word is broken because it doesn't fit its table column.");
                }
            }

            if (borders == TableBorders.Grid)
            {
                _canvas.Emit(new RectangleItem(x, _flow.Cursor, widths[column], row.Height, null, RgbColor.Black, TableBorderWidth) { Line = tableLine });
            }

            cells = cells.Indent(widths[column], 0);
        }

        _canvas.Node = tableNode;
        layout.PlaceMarks(table, _flow.Cursor, _flow.Cursor + row.Height, _measurer.MarkerBaseline(_flow.Cursor + verticalPadding));
        _flow.Advance(row.Height);
    }
}
