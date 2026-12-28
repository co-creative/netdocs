using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The blocks that are never split over pages: images, dividers and empty list items.
/// </summary>
internal sealed class WholeBlockPlacer(LayoutContext layout)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly ILayoutResources _resources = layout.Resources;
    private readonly RgbColor _accent = layout.Accent;

    /// <summary>
    /// Adds an image; <paramref name="caption"/> is the room its caption needs on the same page, and
    /// <paramref name="next"/> the room for all of it with the start of the block after it.
    /// </summary>
    public void AddImage(ImageBlock block, Room? caption, Room? next)
    {
        var (width, height) = _measurer.ResolveFlowImageSize(block, _flow.Area.Width);

        if (height > _flow.ContentHeight + Tolerance)
        {
            throw new InvalidOperationException(
                $"blocks[{block.Index}] image '{block.ImagePath}' is {height / Cm:0.##} cm tall and does not fit " +
                $"on a page ({_flow.ContentHeight / Cm:0.##} cm available).");
        }

        // With its caption when they fit on a page together.
        if (next is { } room && _flow.FitsOnAPage(room))
        {
            _flow.EnsureRoom(room);
        }
        else if (caption is { } below && _flow.FitsOnAPage(below with { Height = height + below.Height }))
        {
            _flow.EnsureRoom(below with { Height = height + below.Height });
        }
        else
        {
            _flow.EnsureRoom(height);
        }

        var x = _flow.Area.Align(block.Alignment, width);

        _canvas.Extend(x, _flow.Cursor, width, height);
        layout.PlaceMarks(block, _flow.Cursor, _flow.Cursor + height, _measurer.MarkerBaseline(_flow.Cursor));
        _canvas.Emit(new ImageItem(block.ImagePath, x, _flow.Cursor, width, height));
        _flow.Advance(height + (block.KeepWithCaption ? ImageSpaceAfter : block.SpaceAfter));
    }

    /// <summary>Adds a divider; <paramref name="next"/> is the room it needs with the start of the block after it.</summary>
    public void AddDivider(DividerBlock block, Room? next, bool inColumns)
    {
        // One that is left out at the top of a page may end this one, without the block after it.
        var together = !block.LeaveOutAtPageTop && next is { } room &&
            _flow.FitsOnAPage(room) && !_flow.Fits(room);
        if (together && !_flow.PageIsEmpty)
        {
            _flow.NewPage(PageBreakCause.KeepWithNext);
        }

        var height = _measurer.HeightOf(block, _flow.Area.Width, []);
        _flow.EnsureRoom(height);
        if (block.LeaveOutAtPageTop && _flow.AtPageTop && _flow.StartedByLayout && !inColumns)
        {
            return;
        }

        var top = _flow.Cursor;
        var color = block.Color ?? _accent;
        var width = block.Ornament is null ? Math.Min(block.Width ?? _flow.Area.Width, _flow.Area.Width) : _flow.Area.Width;
        var left = _flow.Area.Align(block.Alignment, width);
        _canvas.Extend(left, top, width, height);
        if (block.Ornament is { } ornament)
        {
            var (lines, metrics) = _measurer.MeasureText(ornament, _flow.Area.Width);
            for (var i = 0; i < lines.Count; i++)
            {
                _canvas.PlaceLine(lines[i], metrics, ornament.Style.Face, ornament.Style.FontSize, _flow.Area.Left, top + (i * metrics.LineHeight), color, color);
            }
        }
        else
        {
            _canvas.Emit(new LineItem(left, top + (height / 2), left + width, top + (height / 2), height, color));
        }

        layout.PlaceMarks(block, top, top + height, _measurer.MarkerBaseline(top));
        _flow.MoveTo(top + height + block.SpaceAfter);
    }

    /// <summary>Adds a list item without content: only its marker.</summary>
    public void AddEmptyItem(EmptyItemBlock block)
    {
        var lineHeight = _resources.GetFont(FontStyle.Regular).LineHeight(block.FontSize);
        _flow.EnsureRoom(lineHeight);
        _canvas.Extend(_flow.Area.Left, _flow.Cursor, _flow.Area.Width, lineHeight);
        layout.PlaceMarks(block, _flow.Cursor, _flow.Cursor + lineHeight, _measurer.MarkerBaseline(_flow.Cursor));
        _flow.Advance(lineHeight + block.SpaceAfter);
    }
}
