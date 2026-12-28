using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The layout of one document: hands every block to the part that places its kind, and puts the finished pages together.
/// Each part has its own state; what they share is the <see cref="PageFlow"/>.
/// </summary>
internal sealed class LayoutState
{
    private readonly double _pageWidth;
    private readonly double _pageHeight;
    private readonly StructureBuilder _structure = new();
    private readonly PageCanvas _canvas;
    private readonly BlockMeasurer _measurer;
    private readonly PageFurniture _furniture;
    private readonly PageFootnotes _notes;
    private readonly ContainerMarks _marks;
    private readonly PageFlow _flow;
    private readonly LayoutContext _layout;

    private readonly ColumnRows _columns;
    private readonly KeepRules _keep;
    private readonly TextPlacer _text;
    private readonly WholeBlockPlacer _whole;
    private readonly CodePlacer _code;
    private readonly TablePlacer _tables;
    private readonly TocPlacer _tocs;
    private readonly PositionedPlacer _positioned;
    private readonly FloatingImages _floats;

    public LayoutState(DocumentTemplateSpec spec, ILayoutResources resources)
    {
        BaseFontSize = spec.Theme?.FontSize is > 0 ? spec.Theme.FontSize.Value : DefaultFontSize;
        var accent = RgbColor.ParseOrDefault(spec.Theme?.AccentColor, RgbColor.DefaultAccent);
        var text = RgbColor.ParseOrDefault(spec.Theme?.TextColor, RgbColor.Black);

        (_pageWidth, _pageHeight) = ResolvePageSize(spec.Page);
        var marginRight = (spec.Page?.MarginRightCm ?? DefaultMarginCm) * Cm;
        var marginLeft = (spec.Page?.MarginLeftCm ?? DefaultMarginCm) * Cm;
        var body = new FlowArea(marginLeft, Math.Max(1, _pageWidth - marginLeft - marginRight));

        _canvas = new PageCanvas(_structure.Document, spec.Page?.FacingPages == true ? marginRight - marginLeft : 0);
        _measurer = new BlockMeasurer(resources, body, BaseFontSize, spec.Theme?.Hyphenate, spec.Culture, spec.Theme?.EvenSpacing == true);
        _furniture = new PageFurniture(spec, resources, _canvas, _measurer, body.Left, body.Width, _pageHeight);
        var (top, bottom) = (_furniture.BodyTop, _furniture.BodyBottom);
        if (bottom - top < 1)
        {
            throw new InvalidOperationException(
                "The page margins, header and footer leave no room for content.");
        }

        _notes = new PageFootnotes(_canvas, _measurer, _structure, body, top, bottom, text, accent);
        _marks = new ContainerMarks(_canvas, _structure, resources, body, top, BaseFontSize, text, accent, _notes.BottomOf);
        _flow = new PageFlow(_canvas, _notes, _furniture, body, top, bottom);
        _layout = new LayoutContext(_flow, _canvas, _structure, _measurer, _notes, _marks, _furniture, resources, text, accent);

        _columns = new ColumnRows(_layout);
        _keep = new KeepRules(_layout, _columns);
        _text = new TextPlacer(_layout);
        _whole = new WholeBlockPlacer(_layout);
        _code = new CodePlacer(_layout);
        _tables = new TablePlacer(_layout);
        _tocs = new TocPlacer(_layout);
        _positioned = new PositionedPlacer(_layout, _pageWidth, _pageHeight, marginRight);
        _floats = new FloatingImages(_layout, _text, _whole);
        _flow.PageStarted = _floats.PlaceAtPageTop;
    }

    public double BaseFontSize { get; }

    /// <summary>The notes for the bottom of the pages, before any block is added.</summary>
    public void SetNotes(IEnumerable<TextBlock> notes) => _notes.Set(notes);

    /// <summary>Finds the rows of columns, before any block is added.</summary>
    public void SetColumns(IReadOnlyList<LayoutBlock> blocks) => _columns.Find(blocks);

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
        if (_columns.Open is { } done && index >= done.End)
        {
            _columns.End(done);
        }

        // The figures of a section come before the next one.
        if (index > _floats.LastMoved && block is TextBlock { KeepTogether: true, Position: null, HeadingLevel: var level } && _columns.Open is null)
        {
            _floats.StartSection(level);
        }

        if (index <= _floats.LastMoved || (block is ImageBlock { Floats: true, Position: null } image && _floats.MovesAway(image, blocks, index)))
        {
            return;
        }

        if (block is TextBlock { IndentAfterFloat: > 0 } continued && _floats.LastMoved == index - 1)
        {
            block = continued with { FirstLineIndent = continued.IndentAfterFloat };
        }

        _layout.Begin(block, _structure.StructureOf(block));
        _flow.Area = _measurer.AreaOf(block);
        _marks.Close(block);
        _flow.BoxPadding = block.Containers.Sum(container => container.Box?.Padding ?? 0);
        StartBlock(block, blocks, index);
        Place(block, blocks, index);

        // A boxed quote's padding below a last block that has no space after of its own (an image, a table).
        if (block.SpaceAfterQuote > 0)
        {
            _flow.MoveWithinPage(_flow.Cursor + block.SpaceAfterQuote);
        }
    }

    // Moves the cursor to where the block starts: in its column, on a page of its own, or below the block before it.
    private void StartBlock(LayoutBlock block, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        if (_columns.Open is { } open)
        {
            _columns.StartBlock(open, blocks, index);
        }
        else if (_columns.StartingAt(index) is { } row)
        {
            _columns.Start(row, blocks, index, _keep);
        }
        else if (block is TextBlock { PageBreakBefore: { } side, Position: null } chapter)
        {
            _floats.Finish();
            _flow.StartPage(side);
            _flow.Advance(chapter.PageTopSpace);
        }
        else
        {
            _keep.KeepGroupTogether(blocks, index);
            _flow.AddSpaceBefore(BlockMeasurer.SpaceBeforeOf(block));
        }
    }

    private void Place(LayoutBlock block, IReadOnlyList<LayoutBlock> blocks, int index)
    {
        switch (block)
        {
            case TextBlock { Position: { } position }:
                _positioned.Add(block, position);
                break;
            case ImageBlock { Position: { } position }:
                _positioned.Add(block, position);
                break;
            case TextBlock { KeepTogether: true } heading:
                _text.Add(heading, _keep.RoomToStart(blocks, index));
                if (heading.Bands is { } own)
                {
                    _furniture.LeaveOut(own);
                }

                break;
            case TextBlock text:
                _text.Add(text, _keep.RoomAfter(blocks, index));
                break;
            case TableBlock table:
                _tables.Add(table, _keep.RoomAfter(blocks, index));
                break;
            case ImageBlock image:
                _whole.AddImage(image, image.KeepWithCaption && blocks[index + 1] is TextBlock caption ? _measurer.CaptionHeight(caption) : null, image.KeepWithNext ? _keep.RoomToStart(blocks, index) : null);
                break;
            case DividerBlock divider:
                _whole.AddDivider(divider, _keep.RoomToStart(blocks, index), inColumns: _columns.Open is not null);
                break;
            case SpacerBlock when _flow.AtPageTop && _flow.StartedByLayout && _columns.Open is null:
                break;
            case SpacerBlock spacer:
                _flow.AddSpacer(spacer.Height);
                break;
            case PageBreakBlock pageBreak:
                _floats.Finish();
                _flow.NewPage(PageBreakCause.Explicit);
                _flow.TurnTo(pageBreak.Side);
                break;
            case PageBandsBlock bands:
                _furniture.LeaveOut(bands);
                break;
            case EmptyItemBlock empty:
                _whole.AddEmptyItem(empty);
                break;
            case CodeBlock code:
                _code.Add(code, _keep.RoomAfter(blocks, index));
                break;
            case TocBlock toc:
                _tocs.Add(toc);
                break;
            default:
                throw new InvalidOperationException($"blocks[{block.Index}] has an unsupported block type.");
        }
    }

    public LaidOutDocument Finish()
    {
        _flow.BoxPadding = 0;
        _floats.Finish();
        while (_notes.Waiting)
        {
            _flow.NewPage(PageBreakCause.Content);
        }

        _tocs.PlaceNumbers();
        _marks.CloseAll();

        // The bands and the copies of repeated blocks are page furniture.
        _canvas.Node = null;
        var pageCount = _canvas.PageCount;
        var pages = new List<LaidOutPage>(pageCount);
        for (var index = 0; index < pageCount; index++)
        {
            _canvas.BandPage = index;
            _notes.Place(index, _marks);
            _positioned.PlaceRepeated(index);
            _furniture.Place(index, pageCount);
            pages.Add(_canvas.Build(index));
        }

        _canvas.BandPage = null;
        return new LaidOutDocument(_pageWidth, _pageHeight, pages)
        {
            Events = _canvas.Events.ToArray(),
            Structure = _structure.Document,
            Anchors = _canvas.Anchors.ToArray(),
            PageNotes = _notes.Marked,
        };
    }
}
