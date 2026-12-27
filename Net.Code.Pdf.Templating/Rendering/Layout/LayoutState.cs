using System.Globalization;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The flow of a document over its pages: where each block goes, and when a page ends. Measuring, the pages themselves,
/// the notes, the bands and the marks of lists and quotes are its parts.
/// </summary>
internal sealed class LayoutState
{
    private readonly ILayoutResources _resources;
    private readonly StructureBuilder _structure = new();
    private readonly PageCanvas _canvas;
    private readonly BlockMeasurer _measurer;
    private readonly PageFurniture _furniture;
    private readonly PageFootnotes _notes;
    private readonly ContainerMarks _marks;
    private readonly RgbColor _accent;
    private readonly RgbColor _text;

    // The page and the body in it (points).
    private readonly double _pageWidth;
    private readonly double _pageHeight;
    private readonly double _marginRight;
    private readonly double _left;
    private readonly double _width;
    private readonly double _top;
    private readonly double _bottom;

    // Where the next flow block goes on the current page.
    private double _cursor;

    // The padding of the boxed quotes around the block being added, kept free at the top and the bottom of every
    // page part, and where the current page's content starts (below that padding).
    private double _boxPadding;
    private double _contentTop;

    // Whether the layout started the current page itself, not the template: a spacer at its top is left out.
    private bool _startedByLayout;

    // Where the spacers at the top of the current page end, while nothing else is on it.
    private double _spacersEnd;

    // Whether a block with a fixed position is on the current page, one that isn't on the later pages too.
    private bool _hasPositioned;

    // The flow block being added: its left edge and width inside its lists and quotes.
    private double _frameLeft;
    private double _frameWidth;

    // The rows of columns by their first and by their last block, and the one being placed on its page.
    private readonly Dictionary<int, ColumnsRow> _rows = [];
    private readonly Dictionary<int, ColumnsRow> _rowEnds = [];
    private ColumnsRow? _columns;

    // Floating images that didn't fit on their page, for the top of the next, in order; and the index of the last block
    // that moved away with one.
    private readonly Queue<FloatingImage> _floats = [];
    private int _floated = -1;
    private bool _placingFloats;

    // The level of the last heading: the section a float=section belongs to; 0 before the first heading.
    private int _section;

    // Positioned blocks with pages=all|following, and the page numbers of the tables of contents, both placed once every
    // page is known.
    private readonly List<RepeatedBlock> _repeated = [];
    private readonly List<TocNumber> _tocNumbers = [];

    public LayoutState(DocumentTemplateSpec spec, ILayoutResources resources)
    {
        _resources = resources;
        BaseFontSize = spec.Theme?.FontSize is > 0 ? spec.Theme.FontSize.Value : DefaultFontSize;
        _accent = RgbColor.ParseOrDefault(spec.Theme?.AccentColor, RgbColor.DefaultAccent);
        _text = RgbColor.ParseOrDefault(spec.Theme?.TextColor, RgbColor.Black);

        (_pageWidth, _pageHeight) = ResolvePageSize(spec.Page);
        _marginRight = (spec.Page?.MarginRightCm ?? DefaultMarginCm) * Cm;
        _left = (spec.Page?.MarginLeftCm ?? DefaultMarginCm) * Cm;
        _width = Math.Max(1, _pageWidth - _left - _marginRight);

        _canvas = new PageCanvas(_structure.Document, spec.Page?.FacingPages == true ? _marginRight - _left : 0);
        _measurer = new BlockMeasurer(resources, _left, _width, BaseFontSize, spec.Theme?.Hyphenate, spec.Culture);
        _furniture = new PageFurniture(spec, resources, _canvas, _measurer, _left, _width, _pageHeight);
        (_top, _bottom) = (_furniture.BodyTop, _furniture.BodyBottom);
        if (_bottom - _top < 1)
        {
            throw new InvalidOperationException(
                "The page margins, header and footer leave no room for content.");
        }

        _notes = new PageFootnotes(_canvas, _measurer, _structure, _left, _top, _bottom, _text, _accent);
        _marks = new ContainerMarks(_canvas, _structure, resources, _left, _width, _top, BaseFontSize, _text, _accent, _notes.BottomOf);
        NewPage();
    }

    public double BaseFontSize { get; }

    private double ContentHeight => _bottom - _top - (2 * _boxPadding);

    private bool AtPageTop => _cursor <= _contentTop + Tolerance;

    // The bottom of the flow content on the current page: above its notes.
    private double Bottom => _notes.BottomOf(_canvas.PageCount - 1);

    // The bottom of the block being added: above the padding of its boxed quotes as well.
    private double BlockBottom => Bottom - _boxPadding;

    // Nothing on the page yet, not even the rest of a note: moving to the next page gives no more room.
    private bool PageIsEmpty => AtPageTop && !_notes.OnPage;

    // Nothing on the page but spacers, or nothing at all.
    private bool HasOnlySpacers => _cursor <= Math.Max(_contentTop, _spacersEnd) + Tolerance && !_notes.OnPage;

    /// <summary>The notes for the bottom of the pages, before any block is added.</summary>
    public void SetNotes(IEnumerable<TextBlock> notes) => _notes.Set(notes);

    /// <summary>Whether content fits below the cursor with its new notes (<see cref="PageFootnotes.HeightOf"/>).</summary>
    private bool Fits(double height, double notes = 0) =>
        _cursor + height + notes + (notes > 0 && !_notes.OnPage ? NotesOverhead : 0) <= BlockBottom + Tolerance;

    // Starts a new page (or more, past pages the rest of a long note fills) when content doesn't fit on this one.
    private void EnsureRoom(double height, double notes = 0)
    {
        while (!PageIsEmpty && !Fits(height, notes))
        {
            NewPage(PageBreakCause.Content);
        }
    }

    /// <summary>Adds <paramref name="block"/>, which is <paramref name="blocks"/>[<paramref name="index"/>].</summary>
    public void Add(LayoutBlock block, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        _measurer.Line = block.Line;
        try
        {
            AddBlock(block, blocks, index);
        }
        catch (MissingGlyphException ex) when (ex.Line is null && _measurer.Line > 0)
        {
            ex.Line = _measurer.Line;
            throw;
        }
    }

    private void AddBlock(LayoutBlock block, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        if (_columns is { } done && index >= done.End)
        {
            EndColumns(done);
        }

        // The figures of a section come before the next one.
        if (index > _floated && block is TextBlock { KeepTogether: true, Position: null, HeadingLevel: var level } && _columns is null)
        {
            while (_floats.Any(figure => figure.Section >= level))
            {
                NewPage(PageBreakCause.Content);
            }

            _section = level;
        }

        if (index <= _floated || (block is ImageBlock { Floats: true, Position: null } image && FloatsAway(image, blocks, index)))
        {
            return;
        }

        if (block is TextBlock { IndentAfterFloat: > 0 } continued && _floated == index - 1)
        {
            block = continued with { FirstLineIndent = continued.IndentAfterFloat };
        }

        _canvas.Begin(new Origin(KindOf(block), block.Line > 0 ? block.Line : null, block is ImageBlock imageBlock ? imageBlock.DataPaths : [], null));
        _canvas.Node = _structure.StructureOf(block);
        _canvas.OpenLink = null;
        (_frameLeft, _frameWidth) = _measurer.FrameOf(block);
        _marks.Close(block);
        _boxPadding = block.Containers.Sum(container => container.Box?.Padding ?? 0);
        if (_columns is { } open)
        {
            StartInColumn(open, blocks, index);
        }
        else if (_rows.TryGetValue(index, out var row))
        {
            StartColumns(row, blocks, index);
        }
        else if (block is TextBlock { PageBreakBefore: { } start, Position: null } chapter)
        {
            StartPage(start);
            _cursor += chapter.PageTopSpace;
        }
        else
        {
            KeepGroupTogether(blocks, index);
            AddSpaceBefore(block);
        }

        switch (block)
        {
            case TextBlock { Position: { } position } text:
                if (position.Pages != PageRepeat.Following)
                {
                    AddPositionedText(text, position);
                }

                _hasPositioned |= position.Pages == PageRepeat.This;
                RepeatOnLaterPages(text, position);
                break;
            case TextBlock { KeepTogether: true } heading:
                AddFlowText(heading, RoomToStart(blocks, index));
                if (heading.Bands is { } own)
                {
                    _furniture.LeaveOut(own);
                }

                break;
            case TextBlock text:
                AddFlowText(text, RoomAfter(blocks, index));
                break;
            case TableBlock table:
                AddTable(table, RoomAfter(blocks, index));
                break;
            case ImageBlock { Position: { } position } positioned:
                if (position.Pages != PageRepeat.Following)
                {
                    AddPositionedImage(positioned, position);
                }

                _hasPositioned |= position.Pages == PageRepeat.This;
                RepeatOnLaterPages(positioned, position);
                break;
            case ImageBlock flow:
                AddFlowImage(flow, flow.KeepWithCaption && blocks[index + 1] is TextBlock caption ? _measurer.CaptionHeight(caption) : null, flow.KeepWithNext ? RoomToStart(blocks, index) : null);
                break;
            case DividerBlock divider:
                AddDivider(divider, RoomToStart(blocks, index));
                break;
            case SpacerBlock when AtPageTop && _startedByLayout && _columns is null:
                break;
            case SpacerBlock spacer:
                var onlySpacers = HasOnlySpacers;
                _cursor = Math.Min(Bottom, _cursor + spacer.Height);
                _spacersEnd = onlySpacers ? _cursor : _spacersEnd;
                break;
            case PageBreakBlock pageBreak:
                FinishFloats();
                NewPage(PageBreakCause.Explicit);
                TurnTo(pageBreak.Side);
                break;
            case PageBandsBlock bands:
                _furniture.LeaveOut(bands);
                break;
            case EmptyItemBlock empty:
                AddEmptyItem(empty);
                break;
            case CodeBlock code:
                AddCode(code, RoomAfter(blocks, index));
                break;
            case TocBlock toc:
                AddToc(toc);
                break;
            default:
                throw new InvalidOperationException($"blocks[{block.Index}] has an unsupported block type.");
        }

        // A boxed quote's padding below a last block that has no space after of its own (an image, a table).
        if (block.SpaceAfterQuote > 0)
        {
            _cursor = Math.Min(Bottom, _cursor + block.SpaceAfterQuote);
        }
    }

    // The next page for a heading that starts one, unless nothing is on the current page yet (what repeats on every
    // page doesn't count). Spacers at the top of
    // that page are the heading's: their height stays above it.
    private void StartPage(string side)
    {
        FinishFloats();
        var spacers = 0.0;
        if (HasOnlySpacers && !_hasPositioned)
        {
            spacers = _cursor - _contentTop;
        }
        else
        {
            NewPage(PageBreakCause.Explicit);
        }

        TurnTo(side);
        _cursor = _contentTop + spacers;
    }

    /// <summary>A floating image and its caption, on their way to the top of a page, with their structure elements.</summary>
    private sealed record FloatingImage(ImageBlock Image, StructureNode? ImageNode, TextBlock? Caption, StructureNode? CaptionNode)
    {
        /// <summary>The level of the section it stays in: headings of that level and above wait for it; 0 for none.</summary>
        public int Section { get; init; }
    }

    // Whether a floating image doesn't fit below the cursor (or follows one that didn't): it goes to the top of the
    // next page, and the blocks after it go on here. One that fits, or starts a page, stays where it is.
    private bool FloatsAway(ImageBlock image, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        var caption = image.KeepWithCaption ? blocks[index + 1] as TextBlock : null;
        _marks.Close(image);
        _boxPadding = 0;
        _frameLeft = _left;
        _frameWidth = _width;
        var (height, lines) = FloatHeight(image, caption);
        var notes = _notes.HeightOf(lines);
        if (!FitsOnAPage(height, notes) || (_floats.Count == 0 && (PageIsEmpty || Fits(BlockMeasurer.SpaceBeforeOf(image) + height, notes))))
        {
            return false;
        }

        // Their elements now, so a tagged PDF reads them where the template has them.
        _floats.Enqueue(new FloatingImage(image, _structure.StructureOf(image), caption, caption is null ? null : _structure.StructureOf(caption))
        {
            Section = !image.FloatsInSection ? 0 : _section == 0 ? ElementStyles.MaxHeadingLevel : _section
        });
        _floated = caption is null ? index : index + 1;

        // The space below the figure isn't needed between the blocks that are now next to each other.
        while (_floated + 1 < blocks.Count && blocks[_floated + 1] is SpacerBlock)
        {
            _floated++;
        }

        return true;
    }

    private (double Height, IReadOnlyList<TextLine> Lines) FloatHeight(ImageBlock image, TextBlock? caption)
    {
        var height = _measurer.ResolveFlowImageSize(image, _width).Height;
        return caption is null ? (height, []) : _measurer.CaptionHeight(caption) is var below ? (height + below.Height, below.Lines) : default;
    }

    // The waiting floating images that fit at the top of the page that just started. The block being added goes on
    // below them, so what it had set comes back afterwards.
    private void PlaceFloats()
    {
        if (_floats.Count == 0 || _placingFloats)
        {
            return;
        }

        _placingFloats = true;
        var (origin, node, frameLeft, frameWidth, boxPadding, line) = (_canvas.Origin, _canvas.Node, _frameLeft, _frameWidth, _boxPadding, _measurer.Line);
        (_frameLeft, _frameWidth, _boxPadding) = (_left, _width, 0);
        var top = _cursor;
        _contentTop = _top;
        _cursor = _top;
        var placed = false;
        while (_floats.TryPeek(out var next))
        {
            var (height, lines) = FloatHeight(next.Image, next.Caption);
            var before = AtPageTop ? 0 : BlockMeasurer.SpaceBeforeOf(next.Image);
            if (!PageIsEmpty && !Fits(before + height, _notes.HeightOf(lines)))
            {
                break;
            }

            _floats.Dequeue();
            placed = true;
            BeginBlock(next.Image, next.ImageNode);
            _cursor += before;
            AddFlowImage(next.Image, null, null);
            if (next.Caption is { } caption)
            {
                BeginBlock(caption, next.CaptionNode);
                _cursor += caption.SpaceBefore;
                AddFlowText(caption, null);
            }
        }

        _canvas.Begin(origin);
        (_canvas.Node, _frameLeft, _frameWidth, _boxPadding, _measurer.Line) = (node, frameLeft, frameWidth, boxPadding, line);
        _canvas.OpenLink = null;
        _contentTop = _top + (placed ? 0 : boxPadding);
        _cursor = placed ? _cursor + boxPadding : top;
        _placingFloats = false;
    }

    // Before a page break in the template, and at the end: the waiting floating images on pages of their own.
    private void FinishFloats()
    {
        while (_floats.Count != 0)
        {
            NewPage(PageBreakCause.Content);
        }
    }

    private void BeginBlock(LayoutBlock block, StructureNode? node)
    {
        _canvas.Begin(new Origin(KindOf(block), block.Line > 0 ? block.Line : null, block is ImageBlock image ? image.DataPaths : [], null));
        _canvas.Node = node;
        _canvas.OpenLink = null;
        _measurer.Line = block.Line;
    }

    // From an empty page to one on the given side (right: odd): the page in between stays blank, without bands.
    private void TurnTo(string? side)
    {
        if (side is not ("right" or "left") || (_canvas.PageCount % 2 == 1) == (side == "right"))
        {
            return;
        }

        // A page that holds a positioned block isn't blank.
        if (_canvas.ItemsOn(_canvas.PageCount - 1).Count == 0)
        {
            _furniture.LeaveOutAll();
        }

        NewPage(PageBreakCause.Explicit);
    }

    // Space before a block: none at the top of a page, where only the padding of its boxed quotes stays; when it
    // doesn't fit, the page ends and the block starts the next.
    private void AddSpaceBefore(LayoutBlock block)
    {
        if (AtPageTop)
        {
            _contentTop = _top + _boxPadding;
            _cursor = _contentTop;
            return;
        }

        var space = BlockMeasurer.SpaceBeforeOf(block);
        if (space <= 0)
        {
            return;
        }

        if (_cursor + space >= BlockBottom - Tolerance)
        {
            NewPage(PageBreakCause.Content);
            return;
        }

        _cursor += space;
    }

    // pages=all|following: the block goes on every page after the current one, placed when the pages are known.
    private void RepeatOnLaterPages(LayoutBlock block, FramePosition position)
    {
        if (position.Pages != PageRepeat.This)
        {
            _repeated.Add(new RepeatedBlock(block, position, _canvas.Origin, _canvas.PageCount));
        }
    }

    public LaidOutDocument Finish()
    {
        _boxPadding = 0;
        FinishFloats();
        while (_notes.Waiting)
        {
            NewPage(PageBreakCause.Content);
        }

        _boxPadding = 0;
        PlaceTocNumbers();
        _marks.CloseAll();

        // The bands and the copies of repeated blocks are page furniture.
        _canvas.Node = null;
        var pageCount = _canvas.PageCount;
        var pages = new List<LaidOutPage>(pageCount);
        for (var index = 0; index < pageCount; index++)
        {
            _canvas.BandPage = index;
            _notes.Place(index, _marks);
            foreach (var repeated in _repeated.Where(repeated => index >= repeated.FirstPage && !_furniture.IsBlank(index)))
            {
                _canvas.Begin(repeated.Origin);
                switch (repeated.Block)
                {
                    case TextBlock text:
                        AddPositionedText(text, repeated.Position);
                        break;
                    case ImageBlock image:
                        AddPositionedImage(image, repeated.Position);
                        break;
                }
            }

            _furniture.Place(index, pageCount);
            pages.Add(_canvas.Build(index));
        }

        _canvas.BandPage = null;
        return new LaidOutDocument(_pageWidth, _pageHeight, pages)
        {
            Events = _canvas.Events.ToArray(),
            Structure = _structure.Document,
            Anchors = _canvas.Anchors.ToArray(),
        };
    }

    // The first page, without an event.
    private void NewPage()
    {
        _canvas.AddPage();
        _furniture.AddPage();
        _contentTop = _top + _boxPadding;
        _cursor = _contentTop;
        _notes.AddPage(_boxPadding);
    }

    private void NewPage(PageBreakCause cause)
    {
        NewPage();
        _startedByLayout = cause != PageBreakCause.Explicit;
        _spacersEnd = 0;
        _hasPositioned = false;
        var page = _canvas.PageCount;
        var reason = cause switch
        {
            PageBreakCause.Explicit => "a page break in the template",
            PageBreakCause.KeepWithNext => "a block kept with the block after it",
            _ => "content that didn't fit"
        };
        _canvas.AddEvent(new LayoutEvent(
            LayoutEventType.PageBreak,
            page,
            box: null,
            _canvas.Origin.Line,
            dataPath: null,
            string.Create(CultureInfo.InvariantCulture, $"Page {page} starts after {reason}."))
        {
            Cause = cause
        });
        if (cause != PageBreakCause.Explicit)
        {
            PlaceFloats();
        }
    }

    private static LayoutBlockKind? KindOf(LayoutBlock block) => block switch
    {
        TextBlock { KeepTogether: true } => LayoutBlockKind.Heading,
        TextBlock { PageNote: true } => LayoutBlockKind.Footnote,
        TextBlock { Caption: true } => LayoutBlockKind.Caption,
        TextBlock { Containers: [.., { Kind: DocumentContainerKind.ListItem }] } => LayoutBlockKind.ListItem,
        TextBlock { Containers: [.., { Kind: DocumentContainerKind.Quote }] } => LayoutBlockKind.Quote,
        TextBlock => LayoutBlockKind.Paragraph,
        CodeBlock => LayoutBlockKind.Code,
        TableBlock => LayoutBlockKind.Table,
        ImageBlock => LayoutBlockKind.Image,
        DividerBlock => LayoutBlockKind.Divider,
        EmptyItemBlock => LayoutBlockKind.ListItem,
        TocBlock => LayoutBlockKind.TableOfContents,
        _ => null
    };

    // The markers and quote rules around content placed on the current page, and its title for the bands when it is a heading.
    private void PlaceMarks(LayoutBlock block, double top, double bottom, double baseline)
    {
        _furniture.HeadingPlaced(block, _canvas.CurrentPage);
        _marks.Placed(block, top, bottom, baseline);
    }

    private RgbColor TextColor(TextBlock block) => block.Color ?? _text;

    /// <summary>
    /// A code block: its source lines (tabs expanded) broken at the character that no longer fits, never justified.
    /// Each page's part gets the background, drawn before its text, and splits between lines.
    /// </summary>
    private void AddCode(CodeBlock block, Room? following)
    {
        var face = BlockMeasurer.CodeFace(block);
        var font = _resources.GetFont(face);
        var lineHeight = font.LineHeight(block.FontSize);
        var ascent = font.Ascent * block.FontSize;
        if ((2 * CodePadding) + lineHeight > ContentHeight + Tolerance)
        {
            throw new InvalidOperationException(
                $"blocks[{block.Index}] code at {block.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm tall; a " +
                $"line does not fit on a page ({ContentHeight / Cm:0.##} cm available).");
        }

        var lines = _measurer.CodeLines(block, _frameWidth);
        var next = 0;
        while (next < lines.Count)
        {
            EnsureRoom((2 * CodePadding) + lineHeight);

            var count = Math.Clamp((int)Math.Floor((BlockBottom - _cursor - (2 * CodePadding) + Tolerance) / lineHeight), 1, lines.Count - next);
            if (next + count == lines.Count && following is { } room && !Fits((2 * CodePadding) + (count * lineHeight) + block.SpaceAfter + room.Height, _notes.HeightOf(room.Lines)))
            {
                // The next block doesn't start on this page: the last lines go along, if that helps.
                var moved = lines.Count <= WholeLines ? lines.Count : Math.Min(count, LinesPerPage);
                if (count >= moved && FitsOnAPage((2 * CodePadding) + (moved * lineHeight) + block.SpaceAfter + room.Height, _notes.HeightOf(room.Lines)))
                {
                    if (count > moved)
                    {
                        count -= moved;
                    }
                    else if (!PageIsEmpty)
                    {
                        NewPage(PageBreakCause.KeepWithNext);
                        following = null;
                        continue;
                    }
                }
            }

            var height = (2 * CodePadding) + (count * lineHeight);
            _canvas.Extend(_frameLeft, _cursor, _frameWidth, height);
            PlaceMarks(block, _cursor, _cursor + height, _cursor + CodePadding + ascent);
            _canvas.Emit(new RectangleItem(_frameLeft, _cursor, _frameWidth, height, CodeBackground, null, 0));
            for (var i = 0; i < count; i++)
            {
                var (text, width, segments) = lines[next + i];
                if (text.Length != 0)
                {
                    var lineTop = _cursor + CodePadding + (i * lineHeight);
                    foreach (var (piece, offset, pieceWidth) in _measurer.Faced(new StyledText(text, face) { Segments = segments }, block.FontSize, width))
                    {
                        _canvas.Emit(new TextRun(piece.Text, piece.Style, block.FontSize, _frameLeft + CodePadding + offset, lineTop + ascent, pieceWidth, block.Color ?? _text)
                        {
                            Segments = piece.Segments,
                            LineTop = lineTop,
                            LineHeight = lineHeight
                        });
                    }
                }
            }

            next += count;
            _cursor += height;
            if (next < lines.Count)
            {
                NewPage(PageBreakCause.Content);
            }
        }

        _cursor += block.SpaceAfter;
    }

    private void AddEmptyItem(EmptyItemBlock block)
    {
        var lineHeight = _resources.GetFont(FontStyle.Regular).LineHeight(block.FontSize);
        EnsureRoom(lineHeight);
        _canvas.Extend(_frameLeft, _cursor, _frameWidth, lineHeight);
        PlaceMarks(block, _cursor, _cursor + lineHeight, _measurer.MarkerBaseline(_cursor));
        _cursor += lineHeight + block.SpaceAfter;
    }

    /// <summary>
    /// The room (from the cursor) that the block at <paramref name="index"/> needs to start on a page: two lines of a
    /// paragraph (all of one of up to <see cref="WholeLines"/> lines), a table's header and first row, an image with
    /// its caption, all of a block that is kept together. Headings, dividers, spacers and paragraphs kept with the
    /// next block count in full, so a run of them moves with the block after it; positioned blocks are skipped. Null
    /// when there is no block before a page break or the end.
    /// </summary>
    private Room? RoomToStart(IReadOnlyList<LayoutBlock> blocks, int index)
    {
        // Columns that are on one page have their room.
        if (_columns is not null)
        {
            return null;
        }

        var total = 0d;
        var after = 0d;
        var kept = new List<TextLine>();
        // At the end the blocks counted so far need their room, without the space after the last.
        Room? End() => total > 0 ? new(total - after, kept) : null;
        Room Kept(LayoutBlock last, double height) => new(total + height + Math.Max(0, PaddingOf(last) - _boxPadding), kept);
        for (var i = index; i < blocks.Count; i++)
        {
            var block = blocks[i];
            _measurer.Line = block.Line;

            // More than a page: no page has room for all of it.
            if (total > ContentHeight)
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

            total += i > index ? SpaceBeforeAt(blocks, i) : 0;
            if (GroupEnd(blocks, i) is var end && end > i && GroupHeight(blocks, i, end, kept) is var group && total + group <= ContentHeight + Tolerance)
            {
                if (!StaysWithNext(blocks, end - 1))
                {
                    return Kept(blocks[end - 1], group);
                }

                after = SpaceAfterAt(blocks, end - 1);
                total += group + after;
                i = end - 1;
                continue;
            }

            var width = _measurer.FrameOf(block).Width;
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
                    return Kept(block, _measurer.MeasureTableStart(table, width, kept));
                case ImageBlock image:
                    {
                        var height = _measurer.HeightOf(image, width, kept);
                        if (image.KeepWithCaption && blocks[i + 1] is TextBlock caption && _measurer.CaptionHeight(caption) is var below && height + below.Height <= ContentHeight)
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
    private Room? RoomAfter(IReadOnlyList<LayoutBlock> blocks, int index)
    {
        if (!blocks[index].KeepWithNext || index + 1 >= blocks.Count || RoomToStart(blocks, index + 1) is not { } room)
        {
            return null;
        }

        _measurer.Line = blocks[index].Line;
        return room with { Height = SpaceBeforeAt(blocks, index + 1) + room.Height };
    }

    // A caption stays with the next block when its image does.
    private static bool StaysWithNext(IReadOnlyList<LayoutBlock> blocks, int index) =>
        blocks[index].KeepWithNext || (index > 0 && blocks[index - 1] is ImageBlock { KeepWithCaption: true, KeepWithNext: true });

    // The padding of the boxed quotes around a block; not of those in its column, which count in the column's height.
    private static double PaddingOf(LayoutBlock block) =>
        block.Containers.TakeWhile(container => container.Kind != DocumentContainerKind.Column).Sum(container => container.Box?.Padding ?? 0);

    // Whether room fits on an empty page with its notes: only then moving to the next page helps.
    private bool FitsOnAPage(double height, double notes) =>
        height + notes + (notes > 0 ? NotesOverhead : 0) <= ContentHeight + Tolerance;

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
        if (_rows.TryGetValue(index, out var row))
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
            total += after + (i > index ? SpaceBeforeAt(blocks, i) : 0);
            if (_rows.TryGetValue(i, out var row) && row.End <= end)
            {
                total += Measure(row, blocks).Height;
                kept.AddRange(row.Lines);
                i = row.End - 1;
            }
            else
            {
                total += _measurer.HeightOf(blocks[i], _measurer.FrameOf(blocks[i]).Width, kept);
            }

            after = SpaceAfterAt(blocks, i);
        }

        return total;
    }

    // Starts a new page when the blocks kept together from index on don't fit on this one but do on an empty one.
    private void KeepGroupTogether(IReadOnlyList<LayoutBlock> blocks, int index)
    {
        var end = PageIsEmpty || blocks[index] is TextBlock { Position: not null } ? index : GroupEnd(blocks, index);
        if (end == index)
        {
            return;
        }

        var lines = new List<TextLine>();
        var height = GroupHeight(blocks, index, end, lines);
        if (StaysWithNext(blocks, end - 1) && end < blocks.Count && RoomToStart(blocks, end) is { } next)
        {
            // With the start of the block after the group, when a page has room for both.
            var together = height + SpaceAfterAt(blocks, end - 1) + SpaceBeforeAt(blocks, end) + next.Height;
            if (FitsOnAPage(together, _notes.HeightOf(lines.Concat(next.Lines))))
            {
                height = together;
                lines.AddRange(next.Lines);
            }
        }

        _measurer.Line = blocks[index].Line;
        if (FitsOnAPage(height, _notes.HeightOf(lines)) && !Fits(SpaceBeforeAt(blocks, index) + height, _notes.HeightOf(lines)))
        {
            NewPage(PageBreakCause.Content);
            EnsureRoom(height, _notes.HeightOf(lines));
        }
    }

    /// <summary>A row of columns: the blocks from <see cref="Start"/> to <see cref="End"/> (exclusive), column by column.</summary>
    private sealed class ColumnsRow(int start, int end, string alignment, IReadOnlyList<(int Start, int End)> parts, double spaceBefore, double spaceAfter)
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

    private static LayoutContainer? ColumnOf(LayoutBlock block) =>
        block.Containers.FirstOrDefault(container => container.Kind == DocumentContainerKind.Column);

    // The padding of the boxed quotes inside a block's column: at its top and bottom, part of the column's height.
    private static double PaddingInColumn(LayoutBlock block) =>
        block.Containers.SkipWhile(container => container.Kind != DocumentContainerKind.Column).Sum(container => container.Box?.Padding ?? 0);

    /// <summary>Finds the rows of columns and gives every column its place in the text width, before any block is added.</summary>
    public void SetColumns(IReadOnlyList<LayoutBlock> blocks)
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
        if (set + gaps + (shares * MinimumContentWidth) > _width + Tolerance)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"blocks[{index}] is in {row.Columns.Count} columns that don't fit next to each other: ") +
                string.Create(CultureInfo.InvariantCulture, $"their widths and gaps take {(set + gaps) / Cm:0.##} cm of the {_width / Cm:0.##} cm body width") +
                (shares > 0 ? string.Create(CultureInfo.InvariantCulture, $", and a column needs at least {MinimumContentWidth / Cm:0.##} cm.") : "."));
        }

        var share = shares == 0 ? 0 : (_width - set - gaps) / shares;
        var left = 0d;
        foreach (var other in row.Columns)
        {
            var width = other.WidthCm * Cm ?? share;
            if (ReferenceEquals(other, column.Column))
            {
                column.Indent = left;
                column.RightIndent = Math.Max(0, _width - left - width);
                return;
            }

            left += width + (row.GapCm * Cm);
        }
    }

    private double SpaceBeforeAt(IReadOnlyList<LayoutBlock> blocks, int index) =>
        _rows.TryGetValue(index, out var row) ? row.SpaceBefore : BlockMeasurer.SpaceBeforeOf(blocks[index]);

    private double SpaceAfterAt(IReadOnlyList<LayoutBlock> blocks, int index) =>
        _rowEnds.TryGetValue(index, out var row) ? row.SpaceAfter : BlockMeasurer.SpaceAfterOf(blocks[index]);

    private ColumnsRow Measure(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks)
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
                height += (i > start ? BlockMeasurer.SpaceBeforeOf(blocks[i]) : 0) + _measurer.HeightOf(blocks[i], _measurer.FrameOf(blocks[i]).Width, row.Lines) + (i < end - 1 ? BlockMeasurer.SpaceAfterOf(blocks[i]) : 0);
            }

            row.Heights[column] = height;
        }

        row.MeasuredHeight = row.Heights.Max();
        return row;
    }

    // Starts a row of columns on a page that has room for all of it. One taller than a page isn't a row: its columns
    // follow each other, each in its own width.
    private void StartColumns(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        var padding = _boxPadding;
        _boxPadding = PaddingOf(blocks[index]);
        Measure(row, blocks);
        var notes = _notes.HeightOf(row.Lines);
        KeepGroupTogether(blocks, index);
        _measurer.Line = blocks[index].Line;
        if (!FitsOnAPage(row.Height, notes))
        {
            _boxPadding = padding;
            AddSpaceBefore(blocks[index]);
            _canvas.Overflow(
                new LayoutBox(_left, _cursor, _width, Math.Max(0, Bottom - _cursor)),
                null,
                "The columns don't fit on a page next to each other, so they follow each other.");
            return;
        }

        if (!AtPageTop && Fits(row.SpaceBefore + row.Height, notes))
        {
            _cursor += row.SpaceBefore;
        }
        else if (!PageIsEmpty)
        {
            NewPage(PageBreakCause.Content);
            EnsureRoom(row.Height, notes);
        }

        if (AtPageTop)
        {
            _contentTop = _top + _boxPadding;
            _cursor = _contentTop;
        }

        _boxPadding = padding;
        row.Top = _cursor;
        _columns = row;
        StartInColumn(row, blocks, index);
    }

    // Before a block of the row: a column's first goes to the top of the column, another below the one before it.
    private void StartInColumn(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        for (var column = 0; column < row.Parts.Count; column++)
        {
            if (row.Parts[column].Start == index)
            {
                var room = row.Height - row.Heights[column];
                _cursor = row.Top + PaddingInColumn(blocks[index]) + (row.Alignment switch
                {
                    "middle" => room / 2,
                    "bottom" => room,
                    _ => 0,
                });
                return;
            }
        }

        _cursor += BlockMeasurer.SpaceBeforeOf(blocks[index]);
    }

    private void EndColumns(ColumnsRow row)
    {
        _columns = null;
        _cursor = Math.Min(Bottom, row.Top + row.Height + row.SpaceAfter);
    }

    private void AddFlowText(TextBlock block, Room? next)
    {
        var padding = block.FramePadding;
        var (lines, metrics) = _measurer.MeasureText(block, Math.Max(1, _frameWidth - (2 * padding)));
        var lineHeight = metrics.LineHeight;

        if (lines.Count != 0 && lineHeight + (2 * padding) > ContentHeight + Tolerance)
        {
            throw new InvalidOperationException(
                $"blocks[{block.Index}] text at {block.Style.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm " +
                $"tall; a line does not fit on a page ({ContentHeight / Cm:0.##} cm available).");
        }

        // Headings move to the next page as a whole, and with the first line of the next block when that fits on
        // an empty page (otherwise moving wouldn't help); paragraphs split between lines.
        if (block.KeepTogether)
        {
            var alone = (Height: (lines.Count * lineHeight) + (2 * padding), Notes: _notes.HeightOf(lines));
            var needed = next is { } room && FitsOnAPage(room.Height, _notes.HeightOf(room.Lines))
                ? (room.Height, _notes.HeightOf(room.Lines))
                : alone;
            while (!PageIsEmpty && !Fits(needed.Item1, needed.Item2))
            {
                NewPage(Fits(alone.Height, alone.Notes) ? PageBreakCause.KeepWithNext : PageBreakCause.Content);
            }
        }

        // Part by part: the lines that go on the current page, then the rest on the next. A framed paragraph's part is
        // padded and, with a border, framed on its page.
        var placed = 0;
        var partTop = _cursor;
        while (placed < lines.Count)
        {
            var partOnEmptyPage = PageIsEmpty;
            partTop = _cursor;
            _cursor += padding;
            var count = LinesForPage(block, lines, placed, lineHeight, partOnEmptyPage, block.KeepTogether ? null : next);
            for (var index = placed; index < placed + count; index++)
            {
                var line = lines[index];
                _notes.Add([line], _cursor + lineHeight + padding, _boxPadding);
                var box = new LayoutBox(_frameLeft + padding, _cursor, Math.Max(1, _frameWidth - (2 * padding)), lineHeight);
                _canvas.AddAnchor(block.Anchor, box.X, box.Y);
                _canvas.Extend(box.X, box.Y, box.Width, box.Height);
                PlaceMarks(block, _cursor, _cursor + lineHeight, _cursor + metrics.Ascent);
                _canvas.PlaceLine(line, metrics, block.Style.Face, block.Style.FontSize, _frameLeft + padding, _cursor, TextColor(block), _accent);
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

                _cursor += lineHeight;
            }

            placed += count;
            if (placed < lines.Count)
            {
                if (count > 0)
                {
                    CloseFlowFramePart(block, partTop, padding);
                }

                NewPage(PageBreakCause.Content);
            }
        }

        CloseFlowFramePart(block, partTop, padding);
        _cursor += block.SpaceAfter;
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
        while (fitting < rest && Fits(((fitting + 1) * lineHeight) + padding, _notes.HeightOf(lines.Skip(start).Take(fitting + 1))))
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
            if ((pageIsEmpty && count < LinesPerPage) || count < 0 || !FitsOnAPage(height, _notes.HeightOf(tail)))
            {
                return rest;
            }
        }
        else
        {
            count = Math.Max(0, Math.Min(fitting, rest - LinesPerPage));
            if (start == 0 && (isShort || block.KeepWhole) && FitsOnAPage((rest * lineHeight) + (2 * padding), _notes.HeightOf(lines)))
            {
                count = 0;
            }
        }

        if (start == 0 && count < LinesPerPage)
        {
            count = 0;
        }

        return count == 0 && pageIsEmpty ? Math.Max(1, fitting < rest ? Math.Max(fitting - 1, 1) : rest) : count;

        bool HasRoomFor(Room below) => Fits(
            (rest * lineHeight) + padding + block.SpaceAfter + below.Height,
            _notes.HeightOf(lines.Skip(start).Concat(below.Lines)));
    }

    /// <summary>
    /// A table of contents: per entry its title, indented by level below the shallowest, wrapped left of a column
    /// for the page number (as wide as the widest number), an entry kept on one page. The numbers are placed by
    /// <see cref="PlaceTocNumbers"/>, so the layout needs one pass.
    /// </summary>
    private void AddToc(TocBlock toc)
    {
        if (toc.Entries.Count == 0)
        {
            return;
        }

        var face = toc.Style.Face;
        var font = _resources.GetFont(face);
        var fontSize = toc.Style.FontSize;
        var metrics = LineMetrics.Of([face], fontSize, _resources).At(toc.LineHeight, fontSize);
        var numberColumn = font.MeasureWidth(WidestPageNumber.ToString(CultureInfo.InvariantCulture), fontSize) + TocNumberGap;
        var shallowest = toc.Entries.Min(entry => entry.Level);
        var color = toc.Color ?? _text;
        var tocNode = _canvas.Node;
        foreach (var entry in toc.Entries)
        {
            var indent = (entry.Level - shallowest) * TocIndent;
            var width = Math.Max(MinimumContentWidth, _frameWidth - indent - numberColumn);
            var lines = TextLayouter.Layout([new StyledText(entry.Text, face, "#" + entry.Id)], _resources.GetFont, fontSize, width, TextAlignment.Left, fallback: _measurer.Fallbacks);
            var height = lines.Count * metrics.LineHeight;
            EnsureRoom(height);

            _canvas.Node = tocNode is null ? null : new StructureNode(StructureRole.TOCI, tocNode);
            var lineTop = _cursor;
            foreach (var line in lines)
            {
                lineTop = _cursor;
                _canvas.Extend(_frameLeft + indent, _cursor, width, metrics.LineHeight);
                PlaceMarks(toc, _cursor, _cursor + metrics.LineHeight, _cursor + metrics.Ascent);
                _canvas.PlaceLine(line, metrics, face, fontSize, _frameLeft + indent, _cursor, color, color);
                _cursor += metrics.LineHeight;
            }

            var part = _canvas.Part();
            _tocNumbers.Add(new TocNumber(_canvas.CurrentPage, entry.Id, _frameLeft + _frameWidth, lineTop, metrics, face, fontSize, color, _canvas.Node, _canvas.Origin, part, part?.Items.Count ?? 0));
            _cursor += TocEntrySpace;
        }

        _canvas.Node = tocNode;
        _cursor += toc.SpaceAfter;
    }

    // Each table of contents entry's page number, right-aligned on its last line and linked to its heading.
    private void PlaceTocNumbers()
    {
        var pages = _canvas.Anchors.ToDictionary(anchor => anchor.Id, anchor => anchor.Page, StringComparer.Ordinal);
        var inserted = new Dictionary<PartBuilder, int>();
        foreach (var number in _tocNumbers)
        {
            if (!pages.TryGetValue(number.Id, out var page))
            {
                continue;
            }

            var text = page.ToString(CultureInfo.InvariantCulture);
            var width = _resources.GetFont(number.Face).MeasureWidth(text, number.FontSize);
            var x = number.Right - width;
            _canvas.BandPage = number.Page;
            // A link is a Link element (PDF/UA-1 7.18.5), here in the entry's TOCI.
            _canvas.Node = number.Node is null ? null : new StructureNode(StructureRole.Link, number.Node);
            _canvas.Begin(number.Origin);
            if (number.Part is { } part)
            {
                // The number belongs to its entry's part of the report, after the entry's text.
                _canvas.Continue(part);
                inserted.TryGetValue(part, out var before);
                part.Extend(x + _canvas.ShiftOf(_canvas.CurrentPage), number.Top, width, number.Metrics.LineHeight);
                var at = number.ItemIndex + before;
                var count = part.Items.Count;
                _canvas.Emit(new TextRun(text, number.Face, number.FontSize, x, number.Top + number.Metrics.Ascent, width, number.Color)
                {
                    LineTop = number.Top,
                    LineHeight = number.Metrics.LineHeight,
                });
                _canvas.Emit(new LinkItem("#" + number.Id, x, number.Top, width, number.Metrics.LineHeight));
                var added = part.Items.GetRange(count, part.Items.Count - count);
                part.Items.RemoveRange(count, added.Count);
                part.Items.InsertRange(at, added);
                inserted[part] = before + added.Count;
            }
            else
            {
                _canvas.Emit(new TextRun(text, number.Face, number.FontSize, x, number.Top + number.Metrics.Ascent, width, number.Color)
                {
                    LineTop = number.Top,
                    LineHeight = number.Metrics.LineHeight,
                });
                _canvas.Emit(new LinkItem("#" + number.Id, x, number.Top, width, number.Metrics.LineHeight));
            }
        }

        _canvas.BandPage = null;
        _canvas.Node = null;
    }

    private sealed record TocNumber(
        int Page,
        string Id,
        double Right,
        double Top,
        LineMetrics Metrics,
        FontStyle Face,
        double FontSize,
        RgbColor Color,
        StructureNode? Node,
        Origin Origin,
        PartBuilder? Part,
        int ItemIndex);

    /// <summary>Ends the current page's part of a framed paragraph: its bottom padding, then its border.</summary>
    private void CloseFlowFramePart(TextBlock block, double partTop, double padding)
    {
        if (block.Frame is null)
        {
            return;
        }

        _cursor += padding;
        _canvas.Extend(_frameLeft, partTop, _frameWidth, _cursor - partTop);
        if (block.Frame.Border)
        {
            _canvas.Emit(new RectangleItem(_frameLeft, partTop, _frameWidth, _cursor - partTop, null, RgbColor.Black, FrameBorderWidth));
        }
    }

    // Positioned content is placed in page coordinates: facing pages don't move it.
    private void AddPositionedText(TextBlock block, FramePosition position)
    {
        _canvas.Absolute = true;
        try
        {
            AddPositionedTextAt(block, position);
        }
        finally
        {
            _canvas.Absolute = false;
        }
    }

    private void AddPositionedImage(ImageBlock block, FramePosition position)
    {
        _canvas.Absolute = true;
        try
        {
            AddPositionedImageAt(block, position);
        }
        finally
        {
            _canvas.Absolute = false;
        }
    }

    private void AddPositionedTextAt(TextBlock block, FramePosition position)
    {
        var frameWidth = position.Width ?? Math.Max(Cm, _pageWidth - position.Left - _marginRight);
        var textWidth = Math.Max(1, frameWidth - (2 * position.Padding));
        var (lines, metrics) = _measurer.MeasureText(block, textWidth);
        var textHeight = lines.Count * metrics.LineHeight;
        var frame = new LayoutBox(position.Left, position.Top, frameWidth, position.Height ?? (textHeight + (2 * position.Padding)));
        _canvas.Extend(frame.X, frame.Y, frame.Width, frame.Height);
        if (position.Height is { } declared && textHeight + (2 * position.Padding) > declared + Tolerance)
        {
            _canvas.Overflow(frame, BlockMeasurer.FirstPath(lines), "The text is taller than its frame.");
        }

        if (frame.X + frame.Width > _pageWidth + Tolerance || frame.Y + frame.Height > _pageHeight + Tolerance)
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

        _notes.Add(lines, _cursor, _boxPadding);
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
                TextColor(block),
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

    // A flow image; <paramref name="caption"/> is the room its caption needs on the same page, and
    // <paramref name="next"/> the room for all of it with the start of the block after it.
    private void AddFlowImage(ImageBlock block, Room? caption, Room? next)
    {
        var (width, height) = _measurer.ResolveFlowImageSize(block, _frameWidth);

        if (height > ContentHeight + Tolerance)
        {
            throw new InvalidOperationException(
                $"blocks[{block.Index}] image '{block.ImagePath}' is {height / Cm:0.##} cm tall and does not fit " +
                $"on a page ({ContentHeight / Cm:0.##} cm available).");
        }

        // With its caption when they fit on a page together.
        if (next is { } room && FitsOnAPage(room.Height, _notes.HeightOf(room.Lines)))
        {
            EnsureRoom(room.Height, _notes.HeightOf(room.Lines));
        }
        else if (caption is { } below && FitsOnAPage(height + below.Height, _notes.HeightOf(below.Lines)))
        {
            EnsureRoom(height + below.Height, _notes.HeightOf(below.Lines));
        }
        else
        {
            EnsureRoom(height);
        }

        var x = block.Alignment switch
        {
            TextAlignment.Center => _frameLeft + ((_frameWidth - width) / 2),
            TextAlignment.Right => _frameLeft + _frameWidth - width,
            _ => _frameLeft
        };

        _canvas.Extend(x, _cursor, width, height);
        PlaceMarks(block, _cursor, _cursor + height, _measurer.MarkerBaseline(_cursor));
        _canvas.Emit(new ImageItem(block.ImagePath, x, _cursor, width, height));
        _cursor += height + (block.KeepWithCaption ? ImageSpaceAfter : block.SpaceAfter);
    }

    private void AddPositionedImageAt(ImageBlock block, FramePosition position)
    {
        var info = _resources.GetImage(block.ImagePath);
        var (width, height) = ResolveImageSize(block.Width, block.Height, block.KeepAspectRatio, info.NaturalWidth, info.NaturalHeight);
        _canvas.Extend(position.Left, position.Top, width, height);
        if (position.Left + width > _pageWidth + Tolerance || position.Top + height > _pageHeight + Tolerance)
        {
            _canvas.Overflow(
                new LayoutBox(position.Left, position.Top, width, height),
                block.DataPaths.FirstOrDefault(),
                "The image reaches past the edge of the page.");
        }

        _canvas.Emit(new ImageItem(block.ImagePath, position.Left, position.Top, width, height));
    }

    // A divider; <paramref name="next"/> is the room it needs with the start of the block after it.
    private void AddDivider(DividerBlock block, Room? next)
    {
        // One that is left out at the top of a page may end this one, without the block after it.
        var together = !block.LeaveOutAtPageTop && next is { } room &&
            FitsOnAPage(room.Height, _notes.HeightOf(room.Lines)) && !Fits(room.Height, _notes.HeightOf(room.Lines));
        if (together && !PageIsEmpty)
        {
            NewPage(PageBreakCause.KeepWithNext);
        }

        var height = _measurer.HeightOf(block, _frameWidth, []);
        EnsureRoom(height);
        if (block.LeaveOutAtPageTop && AtPageTop && _startedByLayout && _columns is null)
        {
            return;
        }

        var top = _cursor;
        var color = block.Color ?? _accent;
        var width = block.Ornament is null ? Math.Min(block.Width ?? _frameWidth, _frameWidth) : _frameWidth;
        var left = block.Alignment switch
        {
            TextAlignment.Center => _frameLeft + ((_frameWidth - width) / 2),
            TextAlignment.Right => _frameLeft + _frameWidth - width,
            _ => _frameLeft,
        };
        _canvas.Extend(left, top, width, height);
        if (block.Ornament is { } ornament)
        {
            var (lines, metrics) = _measurer.MeasureText(ornament, _frameWidth);
            for (var i = 0; i < lines.Count; i++)
            {
                _canvas.PlaceLine(lines[i], metrics, ornament.Style.Face, ornament.Style.FontSize, _frameLeft, top + (i * metrics.LineHeight), color, color);
            }
        }
        else
        {
            _canvas.Emit(new LineItem(left, top + (height / 2), left + width, top + (height / 2), height, color));
        }

        PlaceMarks(block, top, top + height, _measurer.MarkerBaseline(top));
        _cursor = top + height + block.SpaceAfter;
    }

    private void AddTable(TableBlock table, Room? next)
    {
        var widths = ResolveColumnWidths(table.Columns, _frameWidth);

        RowLayout? header = null;
        if (table.HeaderRow)
        {
            header = _measurer.LayoutRow(
                table.Columns.Select(column => column.Header).ToArray(),
                table.Columns,
                widths,
                _measurer.HeaderText(table),
                HeaderRowVerticalPadding);
            if (header.Height > ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"Table blocks[{table.Index}] header row is {header.Height / Cm:0.##} cm tall and does not fit on " +
                    $"a page ({ContentHeight / Cm:0.##} cm available).");
            }
        }

        var headerHeight = header?.Height ?? 0;
        var available = ContentHeight - headerHeight;
        var rows = new List<RowLayout>(table.Rows.Count);
        for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            var row = _measurer.LayoutRow(table.Rows[rowIndex], table.Columns, widths, _measurer.BodyText(table), BodyRowVerticalPadding);
            if (row.Height > available + Tolerance)
            {
                var below = header is null ? string.Empty : " below the header row";
                throw new InvalidOperationException(
                    $"Table blocks[{table.Index}] row {rowIndex + 1} is {row.Height / Cm:0.##} cm tall and does not " +
                    $"fit on a page{below} ({available / Cm:0.##} cm available).");
            }

            rows.Add(row);
        }

        // The header row starts every page part of the table and must be followed by at least one row.
        var firstRowHeight = rows.Count != 0 ? rows[0].Height : 0;
        var startLines = (header?.Lines ?? []).Concat(rows.Take(1).SelectMany(row => row.Lines)).ToArray();
        var startHeight = headerHeight + firstRowHeight;
        if (rows.Count <= 1 && next is { } start && FitsOnAPage(startHeight + TableSpaceAfter + start.Height, _notes.HeightOf(startLines.Concat(start.Lines))))
        {
            startHeight += TableSpaceAfter + start.Height;
            startLines = [.. startLines, .. start.Lines];
        }

        EnsureRoom(startHeight, _notes.HeightOf(startLines));
        var partOnEmptyPage = PageIsEmpty;

        // The report lists the table's part on each page, then its rows. In the structure the header row is the
        // table's head; repeated on a later page it is page furniture. Without body rows (an empty rowsFrom) the
        // header row sits in the table itself: PDF/UA allows no THead without a TBody.
        var tableOrigin = _canvas.Origin;
        var tableNode = _canvas.Node;
        StructureNode? body = null;
        var tablePart = _canvas.Part();
        var partStart = true;
        var rowsOnPage = 0;
        if (header is not null)
        {
            _notes.Add(header.Lines, _cursor + header.Height + firstRowHeight, _boxPadding);
            var head = tableNode is null ? null : rows.Count > 0 ? new StructureNode(StructureRole.THead, tableNode) : tableNode;
            PlaceRow(table, header, widths, _measurer.HeaderText(table), table.HeaderBackground ?? _accent, table.HeaderColor ?? RgbColor.White, table.HeaderColor ?? RgbColor.White, HeaderRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex: null, head);
            partStart = false;
        }

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            // A row moves with the notes it refers to; alone on its page it stays, and its notes may be split.
            var notes = _notes.HeightOf(rows[rowIndex].Lines);

            // The last row moves along with the start of the block after a table that stays with it.
            var movesAlong = rowIndex > 0 && rowIndex == rows.Count - 1 && next is { } following &&
                _notes.HeightOf(rows[rowIndex].Lines.Concat(following.Lines)) is var allNotes &&
                rows[rowIndex].Height + TableSpaceAfter + following.Height is var together &&
                !Fits(together, allNotes) && FitsOnAPage(headerHeight + together, allNotes);
            if (!(partOnEmptyPage && rowsOnPage == 0) && (movesAlong || !Fits(rows[rowIndex].Height, notes)))
            {
                _canvas.Begin(tableOrigin);
                NewPage(PageBreakCause.Content);
                EnsureRoom(headerHeight + rows[rowIndex].Height, notes);
                partOnEmptyPage = PageIsEmpty;
                rowsOnPage = 0;
                tablePart = _canvas.Part();
                partStart = true;
                if (header is not null)
                {
                    _canvas.AddEvent(new LayoutEvent(
                        LayoutEventType.HeaderRepeated,
                        _canvas.CurrentPage + 1,
                        new LayoutBox(_frameLeft, _cursor, widths.Sum(), header.Height),
                        tableOrigin.Line,
                        dataPath: null,
                        "The table's header row is repeated at the top of the page."));
                    PlaceRow(table, header, widths, _measurer.HeaderText(table), table.HeaderBackground ?? _accent, table.HeaderColor ?? RgbColor.White, table.HeaderColor ?? RgbColor.White, HeaderRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex: null, group: null);
                    partStart = false;
                }
            }

            _notes.Add(rows[rowIndex].Lines, _cursor + rows[rowIndex].Height, _boxPadding);
            rowsOnPage++;
            RgbColor? fill = table.Zebra && rowIndex % 2 == 1 ? ZebraColor : null;
            if (tableNode is not null)
            {
                body ??= new StructureNode(StructureRole.TBody, tableNode);
            }

            PlaceRow(table, rows[rowIndex], widths, _measurer.BodyText(table), fill, table.BodyColor ?? _text, _accent, BodyRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex, body);
            partStart = false;
        }

        _canvas.Begin(tableOrigin);
        _canvas.Node = tableNode;
        _cursor += TableSpaceAfter;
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
        StructureNode? group)
    {
        // The row's element in its group (head or body), a cell element per column; none for a repeated header.
        var tableNode = _canvas.Node;
        var structureRow = group is null ? null : new StructureNode(StructureRole.TR, group);
        _canvas.Node = null;
        var tableWidth = widths.Sum();
        var left = _frameLeft;
        var tableLine = _canvas.Origin.Line;
        _canvas.Begin(new Origin(LayoutBlockKind.TableRow, tableLine, [], rowIndex));
        tablePart?.Extend(left + _canvas.ShiftOf(_canvas.CurrentPage), _cursor, tableWidth, row.Height);
        _canvas.Extend(left, _cursor, tableWidth, row.Height);
        if (fill is { } fillColor)
        {
            // Below the previous row's rule, which is centred on this row's top edge and already drawn; the rule of
            // a first row is drawn after its fill.
            var inset = borders == TableBorders.Rows && !firstOnPage ? TableBorderWidth / 2 : 0;
            _canvas.Emit(new RectangleItem(left, _cursor + inset, tableWidth, row.Height - inset, fillColor, null, 0));
        }

        if (borders == TableBorders.Rows)
        {
            // A rule above the first row of every page part and under every row.
            if (firstOnPage)
            {
                _canvas.Emit(new LineItem(left, _cursor, left + tableWidth, _cursor, TableBorderWidth, RgbColor.Black));
            }

            var bottom = _cursor + row.Height;
            _canvas.Emit(new LineItem(left, bottom, left + tableWidth, bottom, TableBorderWidth, RgbColor.Black));
        }

        var x = left;
        for (var column = 0; column < widths.Count; column++)
        {
            _canvas.Node = structureRow is null ? null : new StructureNode(rowIndex is null ? StructureRole.TH : StructureRole.TD, structureRow);
            _canvas.OpenLink = null;
            var lines = row.Cells[column];
            for (var i = 0; i < lines.Count; i++)
            {
                var top = _cursor + verticalPadding + (i * row.Metrics.LineHeight);
                _canvas.PlaceLine(lines[i], row.Metrics, text.Face, text.FontSize, x + CellHorizontalPadding, top, textColor, linkColor);
                if (lines[i].Overflow)
                {
                    _canvas.Overflow(
                        new LayoutBox(x, _cursor, widths[column], row.Height),
                        lines[i].OverflowPath,
                        "A word is broken because it doesn't fit its table column.");
                }
            }

            if (borders == TableBorders.Grid)
            {
                _canvas.Emit(new RectangleItem(x, _cursor, widths[column], row.Height, null, RgbColor.Black, TableBorderWidth));
            }

            x += widths[column];
        }

        _canvas.Node = tableNode;
        PlaceMarks(table, _cursor, _cursor + row.Height, _measurer.MarkerBaseline(_cursor + verticalPadding));
        _cursor += row.Height;
    }

    // A positioned block with pages=all|following, placed again on every page from FirstPage (0-based) on.
    private sealed record RepeatedBlock(LayoutBlock Block, FramePosition Position, Origin Origin, int FirstPage);

}
