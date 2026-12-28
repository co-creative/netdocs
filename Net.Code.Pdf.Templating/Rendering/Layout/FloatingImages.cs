using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Floating images: one that doesn't fit on its page waits, with its caption, for the top of the next, while the text after
/// it goes on.
/// </summary>
internal sealed class FloatingImages(LayoutContext layout, TextPlacer text, WholeBlockPlacer images)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;

    // The images waiting for the top of the next page, in order.
    private readonly Queue<FloatingImage> _waiting = [];
    private bool _placing;

    // The level of the last heading: the section a float=section belongs to; 0 before the first heading.
    private int _section;

    /// <summary>The index of the last block that moved away with an image; -1 for none.</summary>
    public int LastMoved { get; private set; } = -1;

    /// <summary>A heading starts a section: the figures of the section before it come first.</summary>
    public void StartSection(int level)
    {
        while (_waiting.Any(figure => figure.Section >= level))
        {
            _flow.NewPage(PageBreakCause.Content);
        }

        _section = level;
    }

    /// <summary>
    /// Whether a floating image doesn't fit below the cursor (or follows one that didn't): it goes to the top of the next
    /// page, and the blocks after it go on here. One that fits, or starts a page, stays where it is.
    /// </summary>
    public bool MovesAway(ImageBlock image, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        var caption = image.KeepWithCaption ? blocks[index + 1] as TextBlock : null;
        layout.Marks.Close(image);
        _flow.BoxPadding = 0;
        _flow.Area = _flow.Body;
        var (height, lines) = HeightOf(image, caption);
        var notes = layout.Notes.HeightOf(lines);
        if (!_flow.FitsOnAPage(height, notes) || (_waiting.Count == 0 && (_flow.PageIsEmpty || _flow.Fits(BlockMeasurer.SpaceBeforeOf(image) + height, notes))))
        {
            return false;
        }

        // Their elements now, so a tagged PDF reads them where the template has them.
        _waiting.Enqueue(new FloatingImage(image, layout.Structure.StructureOf(image), caption, caption is null ? null : layout.Structure.StructureOf(caption))
        {
            Section = !image.FloatsInSection ? 0 : _section == 0 ? ElementStyles.MaxHeadingLevel : _section
        });
        LastMoved = caption is null ? index : index + 1;

        // The space below the figure isn't needed between the blocks that are now next to each other.
        while (LastMoved + 1 < blocks.Count && blocks[LastMoved + 1] is SpacerBlock)
        {
            LastMoved++;
        }

        return true;
    }

    /// <summary>
    /// Places the waiting images that fit at the top of the page that just started. The block being added goes on below
    /// them, so what it had set comes back afterwards.
    /// </summary>
    public void PlaceAtPageTop()
    {
        if (_waiting.Count == 0 || _placing)
        {
            return;
        }

        _placing = true;
        var (origin, node, line) = (_canvas.Origin, _canvas.Node, _measurer.Line);
        _flow.PlaceAtTop(PlaceFitting);
        _canvas.Begin(origin);
        (_canvas.Node, _measurer.Line) = (node, line);
        _canvas.OpenLink = null;
        _placing = false;
    }

    /// <summary>Before a page break in the template, and at the end: the waiting images on pages of their own.</summary>
    public void Finish()
    {
        while (_waiting.Count != 0)
        {
            _flow.NewPage(PageBreakCause.Content);
        }
    }

    private bool PlaceFitting()
    {
        var placed = false;
        while (_waiting.TryPeek(out var next))
        {
            var (height, lines) = HeightOf(next.Image, next.Caption);
            var before = _flow.AtPageTop ? 0 : BlockMeasurer.SpaceBeforeOf(next.Image);
            if (!_flow.PageIsEmpty && !_flow.Fits(before + height, layout.Notes.HeightOf(lines)))
            {
                break;
            }

            _waiting.Dequeue();
            placed = true;
            Begin(next.Image, next.ImageNode);
            _flow.Advance(before);
            images.AddImage(next.Image, null, null);
            if (next.Caption is { } caption)
            {
                Begin(caption, next.CaptionNode);
                _flow.Advance(caption.SpaceBefore);
                text.Add(caption, null);
            }
        }

        return placed;
    }

    private void Begin(LayoutBlock block, StructureNode? node)
    {
        layout.Begin(block, node);
        _measurer.Line = block.Line;
    }

    private (double Height, IReadOnlyList<TextLine> Lines) HeightOf(ImageBlock image, TextBlock? caption)
    {
        var height = _measurer.ResolveFlowImageSize(image, _flow.Body.Width).Height;
        return caption is null ? (height, []) : _measurer.CaptionHeight(caption) is var below ? (height + below.Height, below.Lines) : default;
    }

    /// <summary>A floating image and its caption, on their way to the top of a page, with their structure elements.</summary>
    private sealed record FloatingImage(ImageBlock Image, StructureNode? ImageNode, TextBlock? Caption, StructureNode? CaptionNode)
    {
        /// <summary>The level of the section it stays in: headings of that level and above wait for it; 0 for none.</summary>
        public int Section { get; init; }
    }
}
