using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Paragraphs, headings and captions: broken into lines that go on over the pages by the rules for widows, orphans and
/// blocks that stay together.
/// </summary>
internal sealed class TextPlacer(LayoutContext layout)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly PageFootnotes _notes = layout.Notes;
    private readonly RgbColor _textColor = layout.TextColor;
    private readonly RgbColor _accent = layout.Accent;

    /// <summary>Adds a text block; <paramref name="next"/> is the room the block after it needs, when the two stay together.</summary>
    public void Add(TextBlock block, Room? next)
    {
        var padding = block.FramePadding;
        var area = _flow.Area.Inset(padding);
        var (lines, metrics) = _measurer.MeasureText(block, area.Width);
        var lineHeight = metrics.LineHeight;

        if (lines.Count != 0 && lineHeight + (2 * padding) > _flow.ContentHeight + Tolerance)
        {
            throw new InvalidOperationException(
                $"blocks[{block.Index}] text at {block.Style.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm " +
                $"tall; a line does not fit on a page ({_flow.ContentHeight / Cm:0.##} cm available).");
        }

        // Headings move to the next page as a whole, and with the first line of the next block when that fits on
        // an empty page (otherwise moving wouldn't help); paragraphs split between lines.
        if (block.KeepTogether)
        {
            var alone = (Height: (lines.Count * lineHeight) + (2 * padding), Notes: _notes.HeightOf(lines));
            var needed = next is { } room && _flow.FitsOnAPage(room)
                ? (room.Height, _notes.HeightOf(room.Lines))
                : alone;
            while (!_flow.PageIsEmpty && !_flow.Fits(needed.Item1, needed.Item2))
            {
                _flow.NewPage(_flow.Fits(alone.Height, alone.Notes) ? PageBreakCause.KeepWithNext : PageBreakCause.Content);
            }
        }

        // Part by part: the lines that go on the current page, then the rest on the next. A framed paragraph's part is
        // padded and, with a border, framed on its page.
        var placed = 0;
        var partTop = _flow.Cursor;
        while (placed < lines.Count)
        {
            var partOnEmptyPage = _flow.PageIsEmpty;
            partTop = _flow.Cursor;
            _flow.Advance(padding);
            var count = LinesForPage(block, lines, placed, lineHeight, partOnEmptyPage, block.KeepTogether ? null : next);
            for (var index = placed; index < placed + count; index++)
            {
                var line = lines[index];
                _notes.Add([line], _flow.Cursor + lineHeight + padding, _flow.BoxPadding);
                var box = new LayoutBox(area.Left, _flow.Cursor, area.Width, lineHeight);
                _canvas.AddAnchor(block.Anchor, box.X, box.Y);
                _canvas.Extend(box.X, box.Y, box.Width, box.Height);
                layout.PlaceMarks(block, _flow.Cursor, _flow.Cursor + lineHeight, _flow.Cursor + metrics.Ascent);
                _canvas.PlaceLine(line, metrics, block.Style.Face, block.Style.FontSize, area.Left, _flow.Cursor, block.Color ?? _textColor, _accent);
                if (line.Overflow)
                {
                    _canvas.Overflow(box, line.OverflowPath, "A word is broken because it doesn't fit the line.");
                }

                // A line alone on its page, which only a page without room for two lines leaves.
                if (!block.KeepTogether && count == 1 && lines.Count > 1 && (index == 0 || index == lines.Count - 1))
                {
                    _canvas.AddEvent(new LayoutEvent(
                        index == 0 ? LayoutEventType.Orphan : LayoutEventType.Widow,
                        _canvas.CurrentPage + 1,
                        box,
                        _canvas.Origin.Line,
                        BlockMeasurer.FirstPath([line]),
                        index == 0
                            ? "The first line of a paragraph is alone at the bottom of the page."
                            : "The last line of a paragraph is alone at the top of the page."));
                }

                _flow.Advance(lineHeight);
            }

            placed += count;
            if (placed < lines.Count)
            {
                if (count > 0)
                {
                    CloseFramePart(block, partTop, padding);
                }

                _flow.NewPage(PageBreakCause.Content);
            }
        }

        CloseFramePart(block, partTop, padding);
        _flow.Advance(block.SpaceAfter);
    }

    /// <summary>
    /// How many of a paragraph's lines from <paramref name="start"/> on go on the current page: those that fit with
    /// their notes, but at least <see cref="LinesPerPage"/> on this page and on the next, and none when the paragraph is
    /// kept whole, or has to move along with the start of the next block (<paramref name="next"/>). Zero moves on to the
    /// next page; an empty page takes at least one line.
    /// </summary>
    private int LinesForPage(TextBlock block, IReadOnlyList<TextLine> lines, int start, double lineHeight, bool pageIsEmpty, Room? next)
    {
        var padding = block.FramePadding;
        var rest = lines.Count - start;
        var fitting = 0;
        while (fitting < rest && _flow.Fits(((fitting + 1) * lineHeight) + padding, _notes.HeightOf(lines.Skip(start).Take(fitting + 1))))
        {
            fitting++;
        }

        if (block.KeepTogether)
        {
            return pageIsEmpty ? Math.Max(1, fitting) : fitting;
        }

        var isShort = lines.Count <= WholeLines;
        int count;
        if (fitting == rest)
        {
            if (next is not { } room || HasRoomFor(room))
            {
                return rest;
            }

            // The next block doesn't start on this page: the last lines go along, if that helps.
            var moved = isShort || block.KeepWhole ? lines.Count : LinesPerPage;
            var tail = lines.Skip(lines.Count - moved).Concat(room.Lines).ToArray();
            var height = (moved * lineHeight) + (2 * padding) + block.SpaceAfter + room.Height;
            count = rest - moved;
            if ((pageIsEmpty && count < LinesPerPage) || count < 0 || !_flow.FitsOnAPage(height, _notes.HeightOf(tail)))
            {
                return rest;
            }
        }
        else
        {
            count = Math.Max(0, Math.Min(fitting, rest - LinesPerPage));
            if (start == 0 && (isShort || block.KeepWhole) && _flow.FitsOnAPage((rest * lineHeight) + (2 * padding), _notes.HeightOf(lines)))
            {
                count = 0;
            }
        }

        if (start == 0 && count < LinesPerPage)
        {
            count = 0;
        }

        return count == 0 && pageIsEmpty ? Math.Max(1, fitting < rest ? Math.Max(fitting - 1, 1) : rest) : count;

        bool HasRoomFor(Room below) => _flow.Fits(
            (rest * lineHeight) + padding + block.SpaceAfter + below.Height,
            _notes.HeightOf(lines.Skip(start).Concat(below.Lines)));
    }

    /// <summary>Ends the current page's part of a framed paragraph: its bottom padding, then its border.</summary>
    private void CloseFramePart(TextBlock block, double partTop, double padding)
    {
        if (block.Frame is null)
        {
            return;
        }

        _flow.Advance(padding);
        _canvas.Extend(_flow.Area.Left, partTop, _flow.Area.Width, _flow.Cursor - partTop);
        if (block.Frame.Border)
        {
            _canvas.Emit(new RectangleItem(_flow.Area.Left, partTop, _flow.Area.Width, _flow.Cursor - partTop, null, RgbColor.Black, FrameBorderWidth));
        }
    }
}
