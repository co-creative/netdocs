using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Code blocks: lines as they are in the source, on a background, split over the pages between lines.
/// </summary>
internal sealed class CodePlacer(LayoutContext layout)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly PageFootnotes _notes = layout.Notes;
    private readonly ILayoutResources _resources = layout.Resources;
    private readonly RgbColor _textColor = layout.TextColor;

    /// <summary>
    /// A code block: its source lines (tabs expanded) broken at the character that no longer fits, never justified.
    /// Each page's part gets the background, drawn before its text, and splits between lines.
    /// </summary>
    public void Add(CodeBlock block, Room? following)
    {
        var face = BlockMeasurer.CodeFace(block);
        var font = _resources.GetFont(face);
        var lineHeight = font.LineHeight(block.FontSize);
        var ascent = font.Ascent * block.FontSize;
        if ((2 * CodePadding) + lineHeight > _flow.ContentHeight + Tolerance)
        {
            throw new InvalidOperationException(
                $"blocks[{block.Index}] code at {block.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm tall; a " +
                $"line does not fit on a page ({_flow.ContentHeight / Cm:0.##} cm available).");
        }

        var lines = _measurer.CodeLines(block, _flow.Area.Width);
        var next = 0;
        while (next < lines.Count)
        {
            _flow.EnsureRoom((2 * CodePadding) + lineHeight);

            var count = Math.Clamp((int)Math.Floor((_flow.BlockBottom - _flow.Cursor - (2 * CodePadding) + Tolerance) / lineHeight), 1, lines.Count - next);
            if (next + count == lines.Count && following is { } room && !_flow.Fits((2 * CodePadding) + (count * lineHeight) + block.SpaceAfter + room.Height, _notes.HeightOf(room.Lines)))
            {
                // The next block doesn't start on this page: the last lines go along, if that helps.
                var moved = lines.Count <= WholeLines ? lines.Count : Math.Min(count, LinesPerPage);
                if (count >= moved && _flow.FitsOnAPage((2 * CodePadding) + (moved * lineHeight) + block.SpaceAfter + room.Height, _notes.HeightOf(room.Lines)))
                {
                    if (count > moved)
                    {
                        count -= moved;
                    }
                    else if (!_flow.PageIsEmpty)
                    {
                        _flow.NewPage(PageBreakCause.KeepWithNext);
                        following = null;
                        continue;
                    }
                }
            }

            var height = (2 * CodePadding) + (count * lineHeight);
            _canvas.Extend(_flow.Area.Left, _flow.Cursor, _flow.Area.Width, height);
            layout.PlaceMarks(block, _flow.Cursor, _flow.Cursor + height, _flow.Cursor + CodePadding + ascent);
            _canvas.Emit(new RectangleItem(_flow.Area.Left, _flow.Cursor, _flow.Area.Width, height, CodeBackground, null, 0));
            for (var i = 0; i < count; i++)
            {
                var (text, width, segments) = lines[next + i];
                if (text.Length != 0)
                {
                    var lineTop = _flow.Cursor + CodePadding + (i * lineHeight);
                    foreach (var (piece, offset, pieceWidth) in _measurer.Faced(new StyledText(text, face) { Segments = segments }, block.FontSize, width))
                    {
                        _canvas.Emit(new TextRun(piece.Text, piece.Style, block.FontSize, _flow.Area.Left + CodePadding + offset, lineTop + ascent, pieceWidth, block.Color ?? _textColor)
                        {
                            Segments = piece.Segments,
                            LineTop = lineTop,
                            LineHeight = lineHeight
                        });
                    }
                }
            }

            next += count;
            _flow.Advance(height);
            if (next < lines.Count)
            {
                _flow.NewPage(PageBreakCause.Content);
            }
        }

        _flow.Advance(block.SpaceAfter);
    }
}
