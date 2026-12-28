using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// What stays together: the room a block needs to start on a page with the blocks it is kept with, and the groups that
/// move to the next page as a whole.
/// </summary>
internal sealed class KeepRules(LayoutContext layout, ColumnRows columns)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly PageFootnotes _notes = layout.Notes;
    private readonly ILayoutResources _resources = layout.Resources;

    /// <summary>
    /// The room (from the cursor) that the block at <paramref name="index"/> needs to start on a page: two lines of a
    /// paragraph (all of one of up to <see cref="WholeLines"/> lines), a table's header and first row, an image with
    /// its caption, all of a block that is kept together. Headings, dividers, spacers and paragraphs kept with the
    /// next block count in full, so a run of them moves with the block after it; positioned blocks are skipped. Null
    /// when there is no block before a page break or the end.
    /// </summary>
    public Room? RoomToStart(IReadOnlyList<LayoutBlock> blocks, int index)
    {
        // Columns that are on one page have their room.
        if (columns.Open is not null)
        {
            return null;
        }

        var total = 0d;
        var after = 0d;
        var kept = new List<TextLine>();
        // At the end the blocks counted so far need their room, without the space after the last.
        Room? End() => total > 0 ? new(total - after, kept) : null;
        Room Kept(LayoutBlock last, double height) => new(total + height + Math.Max(0, ColumnRows.PaddingOf(last) - _flow.BoxPadding), kept);
        for (var i = index; i < blocks.Count; i++)
        {
            var block = blocks[i];
            _measurer.Line = block.Line;

            // More than a page: no page has room for all of it.
            if (total > _flow.ContentHeight)
            {
                return new(total, kept);
            }

            // A floating image makes room for the block after it.
            if (block is ImageBlock { Floats: true } floating)
            {
                i += floating.KeepWithCaption ? 1 : 0;
                while (i + 1 < blocks.Count && blocks[i + 1] is SpacerBlock)
                {
                    i++;
                }

                continue;
            }

            if (block is TextBlock { Position: not null } or ImageBlock { Position: not null } or PageBandsBlock)
            {
                continue;
            }

            if (block is PageBreakBlock || (i > index && block is TextBlock { PageBreakBefore: not null }))
            {
                return End();
            }

            total += i > index ? columns.SpaceBeforeAt(blocks, i) : 0;
            if (GroupEnd(blocks, i) is var end && end > i && GroupHeight(blocks, i, end, kept) is var group && total + group <= _flow.ContentHeight + Tolerance)
            {
                if (!StaysWithNext(blocks, end - 1))
                {
                    return Kept(blocks[end - 1], group);
                }

                after = columns.SpaceAfterAt(blocks, end - 1);
                total += group + after;
                i = end - 1;
                continue;
            }

            var width = _measurer.AreaOf(block).Width;
            switch (block)
            {
                case TextBlock { KeepTogether: true } heading:
                    after = heading.SpaceAfter;
                    total += _measurer.HeightOf(heading, width, kept) + after;
                    continue;
                case TextBlock paragraph:
                    {
                        var (lines, metrics) = _measurer.MeasureText(paragraph, Math.Max(1, width - (2 * paragraph.FramePadding)));
                        if (lines.Count > WholeLines)
                        {
                            kept.AddRange(lines.Take(LinesPerPage));
                            return Kept(block, paragraph.FramePadding + (LinesPerPage * metrics.LineHeight));
                        }

                        kept.AddRange(lines);
                        var height = (2 * paragraph.FramePadding) + (lines.Count * metrics.LineHeight);
                        if (!paragraph.KeepWithNext)
                        {
                            return Kept(block, height);
                        }

                        after = paragraph.SpaceAfter;
                        total += height + after;
                        continue;
                    }
                case TableBlock { KeepWithNext: true, Rows.Count: <= 1 } or CodeBlock { KeepWithNext: true } when WholeBlock(block, width, kept) is { } whole:
                    after = BlockMeasurer.SpaceAfterOf(block);
                    total += whole + after;
                    continue;
                case TableBlock table:
                    return Kept(block, _measurer.MeasureTableStart(table, width, _flow.ContentHeight, kept));
                case ImageBlock image:
                    {
                        var height = _measurer.HeightOf(image, width, kept);
                        if (image.KeepWithCaption && blocks[i + 1] is TextBlock caption && _measurer.CaptionHeight(caption) is var below && height + below.Height <= _flow.ContentHeight)
                        {
                            kept.AddRange(below.Lines);
                            height += below.Height;
                            i++;
                        }

                        if (!image.KeepWithNext)
                        {
                            return Kept(block, height);
                        }

                        after = BlockMeasurer.SpaceAfterOf(blocks[i]);
                        total += height + after;
                        continue;
                    }
                case CodeBlock code:
                    return Kept(block, (2 * CodePadding) + _resources.GetFont(BlockMeasurer.CodeFace(code)).LineHeight(code.FontSize));
                case EmptyItemBlock:
                    return Kept(block, _measurer.HeightOf(block, width, kept));
                case DividerBlock:
                    after = BlockMeasurer.SpaceAfterOf(block);
                    total += _measurer.HeightOf(block, width, kept) + after;
                    continue;
                case SpacerBlock spacer:
                    after += spacer.Height;
                    total += spacer.Height;
                    continue;
                default:
                    return null;
            }
        }

        return End();
    }

    // The height of a table or code block too short to split; null for a longer one.
    private double? WholeBlock(LayoutBlock block, double width, List<TextLine> kept) =>
        block is CodeBlock code && _measurer.CodeLines(code, width).Count > WholeLines ? null : _measurer.HeightOf(block, width, kept);

    /// <summary>
    /// The room the block after <paramref name="index"/> needs to start, with the space before it, when the block at
    /// <paramref name="index"/> stays with it; else null.
    /// </summary>
    public Room? RoomAfter(IReadOnlyList<LayoutBlock> blocks, int index)
    {
        if (!blocks[index].KeepWithNext || index + 1 >= blocks.Count || RoomToStart(blocks, index + 1) is not { } room)
        {
            return null;
        }

        _measurer.Line = blocks[index].Line;
        return room with { Height = columns.SpaceBeforeAt(blocks, index + 1) + room.Height };
    }

    // A caption stays with the next block when its image does.
    private static bool StaysWithNext(IReadOnlyList<LayoutBlock> blocks, int index) =>
        blocks[index].KeepWithNext || (index > 0 && blocks[index - 1] is ImageBlock { KeepWithCaption: true, KeepWithNext: true });

    // The end (exclusive) of the blocks kept together that start at index: those of the outermost quote or list
    // item with keepTogether that starts there, or the block itself; index when there are none.
    private int GroupEnd(IReadOnlyList<LayoutBlock> blocks, int index)
    {
        // A :::group and a quote or item may start together: the one that reaches furthest.
        var whole = index;
        var before = index > 0 ? blocks[index - 1].Groups : [];
        if (blocks[index].Groups.FirstOrDefault(group => !before.Contains(group)) is { } directive)
        {
            whole = index + 1;
            while (whole < blocks.Count && blocks[whole].Groups.Contains(directive))
            {
                whole++;
            }
        }

        // Columns stay together, next to each other.
        if (columns.StartingAt(index) is { } row)
        {
            whole = Math.Max(whole, row.End);
        }

        var path = blocks[index].Containers;
        var previous = index > 0 ? blocks[index - 1].Containers : [];
        if (path.FirstOrDefault(container => container.KeepWhole && !previous.Contains(container)) is not { } group)
        {
            return Math.Max(whole, blocks[index].KeepWhole ? index + 1 : index);
        }

        var end = index + 1;
        while (end < blocks.Count && blocks[end].Containers.Contains(group))
        {
            end++;
        }

        return Math.Max(whole, end);
    }

    // The height of blocks index to end, without the space before the first and after the last. Adds their lines to kept.
    private double GroupHeight(IReadOnlyList<LayoutBlock> blocks, int index, int end, List<TextLine> kept)
    {
        var total = 0d;
        var after = 0d;
        for (var i = index; i < end; i++)
        {
            if (blocks[i] is TextBlock { Position: not null } or ImageBlock { Position: not null })
            {
                continue;
            }

            _measurer.Line = blocks[i].Line;
            total += after + (i > index ? columns.SpaceBeforeAt(blocks, i) : 0);
            if (columns.StartingAt(i) is { } row && row.End <= end)
            {
                total += columns.Measure(row, blocks).Height;
                kept.AddRange(row.Lines);
                i = row.End - 1;
            }
            else
            {
                total += _measurer.HeightOf(blocks[i], _measurer.AreaOf(blocks[i]).Width, kept);
            }

            after = columns.SpaceAfterAt(blocks, i);
        }

        return total;
    }

    /// <summary>Starts a new page when the blocks kept together from an index on don't fit on this one but do on an empty one.</summary>
    public void KeepGroupTogether(IReadOnlyList<LayoutBlock> blocks, int index)
    {
        var end = _flow.PageIsEmpty || blocks[index] is TextBlock { Position: not null } ? index : GroupEnd(blocks, index);
        if (end == index)
        {
            return;
        }

        var lines = new List<TextLine>();
        var height = GroupHeight(blocks, index, end, lines);
        if (StaysWithNext(blocks, end - 1) && end < blocks.Count && RoomToStart(blocks, end) is { } next)
        {
            // With the start of the block after the group, when a page has room for both.
            var together = height + columns.SpaceAfterAt(blocks, end - 1) + columns.SpaceBeforeAt(blocks, end) + next.Height;
            if (_flow.FitsOnAPage(together, _notes.HeightOf(lines.Concat(next.Lines))))
            {
                height = together;
                lines.AddRange(next.Lines);
            }
        }

        _measurer.Line = blocks[index].Line;
        if (_flow.FitsOnAPage(height, _notes.HeightOf(lines)) && !_flow.Fits(columns.SpaceBeforeAt(blocks, index) + height, _notes.HeightOf(lines)))
        {
            _flow.NewPage(PageBreakCause.Content);
            _flow.EnsureRoom(height, _notes.HeightOf(lines));
        }
    }
}
