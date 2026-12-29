using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Blocks at a fixed place on the page, on one page or repeated on the later ones. They never move the cursor.
/// </summary>
internal sealed class PositionedPlacer(LayoutContext layout, double pageWidth, double pageHeight, double marginRight)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly PageFootnotes _notes = layout.Notes;
    private readonly ILayoutResources _resources = layout.Resources;
    private readonly RgbColor _textColor = layout.TextColor;
    private readonly RgbColor _accent = layout.Accent;

    private readonly List<RepeatedBlock> _repeated = [];

    /// <summary>Places a block on the current page and, with pages=all or following, on every later one once the pages are known.</summary>
    public void Add(LayoutBlock block, FramePosition position)
    {
        if (position.Pages == PageRepeat.This)
        {
            Place(block, position);
            _flow.HasPositioned = true;
            return;
        }

        var links = new RepeatedLinks(position.Pages == PageRepeat.Following ? _canvas.Node : null);
        if (position.Pages == PageRepeat.All)
        {
            _canvas.PlaceOriginal(links, () => Place(block, position));
        }

        _repeated.Add(new RepeatedBlock(block, position, _canvas.Origin, _canvas.PageCount, links));
    }

    /// <summary>Places the repeated blocks on page index <paramref name="page"/>; a blank page takes none.</summary>
    public void PlaceRepeated(int page)
    {
        foreach (var repeated in _repeated.Where(repeated => page >= repeated.FirstPage && !layout.Furniture.IsBlank(page)))
        {
            _canvas.Begin(repeated.Origin);
            _canvas.PlaceCopy(repeated.Links, () => Place(repeated.Block, repeated.Position));
        }
    }

    // Positioned content is placed in page coordinates: facing pages don't move it.
    private void Place(LayoutBlock block, FramePosition position)
    {
        _canvas.Absolute = true;
        try
        {
            switch (block)
            {
                case TextBlock text:
                    PlaceText(text, position);
                    break;
                case ImageBlock image:
                    PlaceImage(image, position);
                    break;
            }
        }
        finally
        {
            _canvas.Absolute = false;
        }
    }

    private void PlaceText(TextBlock block, FramePosition position)
    {
        var frameWidth = position.Width ?? Math.Max(Cm, pageWidth - position.Left - marginRight);
        var textWidth = Math.Max(1, frameWidth - (2 * position.Padding));
        var (lines, metrics) = _measurer.MeasureText(block, textWidth);
        var textHeight = lines.Count * metrics.LineHeight;
        var frame = new LayoutBox(position.Left, position.Top, frameWidth, position.Height ?? (textHeight + (2 * position.Padding)));
        _canvas.Extend(frame.X, frame.Y, frame.Width, frame.Height);
        if (position.Height is { } declared && textHeight + (2 * position.Padding) > declared + Tolerance)
        {
            _canvas.Overflow(frame, BlockMeasurer.FirstPath(lines), "The text is taller than its frame.");
        }

        if (frame.X + frame.Width > pageWidth + Tolerance || frame.Y + frame.Height > pageHeight + Tolerance)
        {
            _canvas.Overflow(frame, BlockMeasurer.FirstPath(lines), "The frame reaches past the edge of the page.");
        }

        if (position.Border)
        {
            var frameHeight = position.Height ?? (textHeight + (2 * position.Padding));
            _canvas.Emit(new RectangleItem(
                position.Left,
                position.Top,
                frameWidth,
                frameHeight,
                null,
                RgbColor.Black,
                FrameBorderWidth));
        }

        _notes.Add(lines, _flow.Cursor, _flow.BoxPadding);
        for (var i = 0; i < lines.Count; i++)
        {
            var top = position.Top + position.Padding + (i * metrics.LineHeight);
            _canvas.PlaceLine(
                lines[i],
                metrics,
                block.Style.Face,
                block.Style.FontSize,
                position.Left + position.Padding,
                top,
                block.Color ?? _textColor,
                _accent);
            if (lines[i].Overflow)
            {
                _canvas.Overflow(
                    new LayoutBox(position.Left + position.Padding, top, textWidth, metrics.LineHeight),
                    lines[i].OverflowPath,
                    "A word is broken because it doesn't fit the line.");
            }
        }
    }

    private void PlaceImage(ImageBlock block, FramePosition position)
    {
        var info = _resources.GetImage(block.ImagePath);
        var (width, height) = ResolveImageSize(block.Width, block.Height, block.KeepAspectRatio, info.NaturalWidth, info.NaturalHeight);
        _canvas.Extend(position.Left, position.Top, width, height);
        if (position.Left + width > pageWidth + Tolerance || position.Top + height > pageHeight + Tolerance)
        {
            _canvas.Overflow(
                new LayoutBox(position.Left, position.Top, width, height),
                block.DataPaths.FirstOrDefault(),
                "The image reaches past the edge of the page.");
        }

        _canvas.PlaceImage(block, position.Left, position.Top, width, height);
    }

    // A positioned block with pages=all|following, placed again on every page from FirstPage (0-based) on.
    private sealed record RepeatedBlock(LayoutBlock Block, FramePosition Position, Origin Origin, int FirstPage, RepeatedLinks Links);
}
