using System.Globalization;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The cursor and the page breaks: where the next flow block goes, what still fits on the current page above its notes,
/// and when the next page starts. It knows nothing of the kinds of blocks.
/// </summary>
internal sealed class PageFlow
{
    private readonly PageCanvas _canvas;
    private readonly PageFootnotes _notes;
    private readonly PageFurniture _furniture;
    private readonly double _top;
    private readonly double _bottom;

    // Where the current page's content starts: below the padding of the boxed quotes it started in.
    private double _contentTop;

    // Where the spacers at the top of the current page end, while nothing else is on it.
    private double _spacersEnd;

    /// <summary>Starts the flow on a first page, between <paramref name="top"/> and <paramref name="bottom"/>.</summary>
    public PageFlow(PageCanvas canvas, PageFootnotes notes, PageFurniture furniture, FlowArea body, double top, double bottom)
    {
        (_canvas, _notes, _furniture, _top, _bottom) = (canvas, notes, furniture, top, bottom);
        Body = body;
        Area = body;
        AddPage();
    }

    /// <summary>Called when the layout, not the template, started a page: what waits for its top goes there.</summary>
    public Action? PageStarted { get; set; }

    /// <summary>The body of the page.</summary>
    public FlowArea Body { get; }

    /// <summary>The place of the block being added, inside its lists and quotes.</summary>
    public FlowArea Area { get; set; }

    /// <summary>
    /// The padding of the boxed quotes around the block being added, kept free at the top and the bottom of every page part.
    /// </summary>
    public double BoxPadding { get; set; }

    /// <summary>Where the next flow block goes on the current page.</summary>
    public double Cursor { get; private set; }

    /// <summary>Whether the layout started the current page itself, not the template: a spacer at its top is left out.</summary>
    public bool StartedByLayout { get; private set; }

    /// <summary>Whether a block with a fixed position is on the current page, one that isn't on the later pages too.</summary>
    public bool HasPositioned { get; set; }

    /// <summary>The height of an empty page inside the padding of the boxed quotes.</summary>
    public double ContentHeight => _bottom - _top - (2 * BoxPadding);

    public bool AtPageTop => Cursor <= _contentTop + Tolerance;

    /// <summary>The bottom of the flow content on the current page: above its notes.</summary>
    public double Bottom => _notes.BottomOf(_canvas.PageCount - 1);

    /// <summary>The bottom of the block being added: above the padding of its boxed quotes as well.</summary>
    public double BlockBottom => Bottom - BoxPadding;

    /// <summary>Nothing on the page yet, not even the rest of a note: moving to the next page gives no more room.</summary>
    public bool PageIsEmpty => AtPageTop && !_notes.OnPage;

    // Nothing on the page but spacers, or nothing at all.
    private bool HasOnlySpacers => Cursor <= Math.Max(_contentTop, _spacersEnd) + Tolerance && !_notes.OnPage;

    /// <summary>Whether content fits below the cursor with its new notes (<see cref="PageFootnotes.HeightOf"/>).</summary>
    public bool Fits(double height, double notes = 0) =>
        Cursor + height + notes + (notes > 0 && !_notes.OnPage ? NotesOverhead : 0) <= BlockBottom + Tolerance;

    /// <summary>Whether a room fits below the cursor with the notes of its lines.</summary>
    public bool Fits(Room room) => Fits(room.Height, _notes.HeightOf(room.Lines));

    /// <summary>Whether content fits on an empty page with its notes: only then moving to the next page helps.</summary>
    public bool FitsOnAPage(double height, double notes) =>
        height + notes + (notes > 0 ? NotesOverhead : 0) <= ContentHeight + Tolerance;

    /// <summary>Whether a room fits on an empty page with the notes of its lines.</summary>
    public bool FitsOnAPage(Room room) => FitsOnAPage(room.Height, _notes.HeightOf(room.Lines));

    /// <summary>Starts a new page (or more, past pages the rest of a long note fills) when content doesn't fit on this one.</summary>
    public void EnsureRoom(double height, double notes = 0)
    {
        while (!PageIsEmpty && !Fits(height, notes))
        {
            NewPage(PageBreakCause.Content);
        }
    }

    /// <summary>Starts a new page when a room doesn't fit on this one with the notes of its lines.</summary>
    public void EnsureRoom(Room room) => EnsureRoom(room.Height, _notes.HeightOf(room.Lines));

    /// <summary>Moves the cursor down.</summary>
    public void Advance(double height) => Cursor += height;

    /// <summary>Moves the cursor to a place on the current page.</summary>
    public void MoveTo(double y) => Cursor = y;

    /// <summary>Moves the cursor to a place on the current page, but not below the bottom of its content.</summary>
    public void MoveWithinPage(double y) => Cursor = Math.Min(Bottom, y);

    /// <summary>A spacer: a page that has nothing else still counts as one without content.</summary>
    public void AddSpacer(double height)
    {
        var onlySpacers = HasOnlySpacers;
        MoveWithinPage(Cursor + height);
        _spacersEnd = onlySpacers ? Cursor : _spacersEnd;
    }

    /// <summary>
    /// Space before a block: none at the top of a page, where only the padding of its boxed quotes stays; when it doesn't
    /// fit, the page ends and the block starts the next.
    /// </summary>
    public void AddSpaceBefore(double space)
    {
        if (AtPageTop)
        {
            StartContent();
            return;
        }

        if (space <= 0)
        {
            return;
        }

        if (Cursor + space >= BlockBottom - Tolerance)
        {
            NewPage(PageBreakCause.Content);
            return;
        }

        Cursor += space;
    }

    /// <summary>Puts the cursor at the top of the page, below the padding of the boxed quotes.</summary>
    public void StartContent()
    {
        _contentTop = _top + BoxPadding;
        Cursor = _contentTop;
    }

    /// <summary>Ends the page and starts the next.</summary>
    public void NewPage(PageBreakCause cause)
    {
        AddPage();
        StartedByLayout = cause != PageBreakCause.Explicit;
        _spacersEnd = 0;
        HasPositioned = false;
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
            PageStarted?.Invoke();
        }
    }

    /// <summary>
    /// The next page, on the given side, for a heading that starts one, unless nothing is on the current page yet (what
    /// repeats on every page doesn't count). Spacers at the top of that page are the heading's: their height stays above it.
    /// </summary>
    public void StartPage(string side)
    {
        var spacers = 0.0;
        if (HasOnlySpacers && !HasPositioned)
        {
            spacers = Cursor - _contentTop;
        }
        else
        {
            NewPage(PageBreakCause.Explicit);
        }

        TurnTo(side);
        Cursor = _contentTop + spacers;
    }

    /// <summary>From an empty page to one on the given side (right: odd): the page in between stays blank, without bands.</summary>
    public void TurnTo(string? side)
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

    /// <summary>
    /// Lets <paramref name="place"/> put blocks of their own at the top of the page that just started, over the whole body;
    /// it returns whether it placed any. The block being added goes on below them, in its own area.
    /// </summary>
    public void PlaceAtTop(Func<bool> place)
    {
        var (area, boxPadding, cursor) = (Area, BoxPadding, Cursor);
        (Area, BoxPadding) = (Body, 0);
        StartContent();
        var placed = place();
        (Area, BoxPadding) = (area, boxPadding);
        _contentTop = _top + (placed ? 0 : boxPadding);
        Cursor = placed ? Cursor + boxPadding : cursor;
    }

    // A page without an event: the first, or the one of a page break.
    private void AddPage()
    {
        _canvas.AddPage();
        _furniture.AddPage();
        StartContent();
        _notes.AddPage(BoxPadding);
    }
}
