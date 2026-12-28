using System.Globalization;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The notes at the bottom of the pages (<c>page.footnotes: page</c>): which a page has, the height they take from its
/// content, and what goes on to the next page.
/// </summary>
internal sealed class PageFootnotes(
    PageCanvas canvas,
    BlockMeasurer measurer,
    StructureBuilder structure,
    FlowArea body,
    double bodyTop,
    double bodyBottom,
    RgbColor textColor,
    RgbColor accent)
{
    // Every note by its id, the destinations of those placed on the current page by their key, the pages of those with marks, how often each was placed, each page's parts of notes and
    // the height they take, and what is left of the notes that didn't fit, for the next page.
    private readonly Dictionary<string, TextBlock> _notes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PageNote> _measuredNotes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _placedNotes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(int Page, string Id)> _marked = [];
    private readonly Dictionary<string, int> _copies = new(StringComparer.Ordinal);
    private readonly List<List<NotePart>> _pageNotes = [];
    private readonly List<double> _notesHeights = [];
    private readonly List<NotePart> _carriedNotes = [];

    /// <summary>Whether the current page has a note, or the rest of one.</summary>
    public bool OnPage => _pageNotes[^1].Count != 0;

    /// <summary>The pages (from 1) of the references to notes with marks, and of the starts of these notes, in order.</summary>
    public IReadOnlyList<(int Page, string Id)> Marked => _marked;

    /// <summary>Whether the rest of a note waits for the next page.</summary>
    public bool Waiting => _carriedNotes.Count != 0;

    /// <summary>The bottom of the flow content on page index <paramref name="page"/>: above its notes.</summary>
    public double BottomOf(int page) => bodyBottom - _notesHeights[page];

    /// <summary>Starts a page, with the rest of the notes that didn't fit on the one before; they count as notes of this page.</summary>
    public void AddPage(double boxPadding)
    {
        _pageNotes.Add([]);
        _notesHeights.Add(0);
        NotePart[] carried = [.. _carriedNotes];
        _carriedNotes.Clear();
        _placedNotes.Clear();
        foreach (var part in carried)
        {
            _placedNotes[KeyOf(part.Note.Block)] = part.Anchor;
            AddPart(part, bodyTop, boxPadding);
        }
    }

    /// <summary>The notes for the bottom of the pages, before any block is added.</summary>
    public void Set(IEnumerable<TextBlock> notes)
    {
        foreach (var note in notes)
        {
            _notes[note.Anchor!] = note;
        }
    }

    // The notes the lines refer to that aren't on the page yet, in order.
    private IEnumerable<PageNote> New(IEnumerable<TextLine> lines)
    {
        if (_notes.Count == 0 || canvas.BandPage is not null)
        {
            return [];
        }

        return References(lines)
            .DistinctBy(id => KeyOf(_notes[id]), StringComparer.OrdinalIgnoreCase)
            .Where(id => !_placedNotes.ContainsKey(KeyOf(_notes[id])))
            .Select(Measure);
    }

    // The ids of the notes the lines refer to.
    private IEnumerable<string> References(IEnumerable<TextLine> lines) =>
        lines
            .SelectMany(line => line.Segments)
            .Where(segment => segment is { Superscript: true, Link: ['#', ..] })
            .Select(segment => segment.Link![1..])
            .Where(_notes.ContainsKey);

    // A note with a mark is made for one reference, and the references to one label on a page share a note.
    private static string KeyOf(TextBlock note) => note.NoteLabel ?? note.Anchor!;

    private PageNote Measure(string id)
    {
        if (!_measuredNotes.TryGetValue(id, out var note))
        {
            var block = _notes[id];
            var line = measurer.Line;
            measurer.Line = block.Line;
            var (lines, metrics) = measurer.MeasureText(block, measurer.AreaOf(block).Width);
            measurer.Line = line;
            note = new PageNote(block, lines, metrics);
            _measuredNotes[id] = note;
        }

        return note;
    }

    /// <summary>
    /// The height of the new notes the lines refer to; 0 while the rest of an earlier note waits for the next page,
    /// since they then follow it there.
    /// </summary>
    public double HeightOf(IEnumerable<TextLine> lines) =>
        _carriedNotes.Count != 0 ? 0 : New(lines).Sum(note => note.Lines.Count * note.Metrics.LineHeight);

    /// <summary>
    /// Puts the new notes of placed lines at the bottom of the page, below content that ends at
    /// <paramref name="contentBottom"/>; what doesn't fit goes to the next page.
    /// </summary>
    public void Add(IEnumerable<TextLine> lines, double contentBottom, double boxPadding)
    {
        if (_notes.Count == 0 || canvas.BandPage is not null)
        {
            return;
        }

        var ids = References(lines).ToArray();
        Repeat(lines);
        foreach (var note in New(lines).ToArray())
        {
            // Every copy is a destination of its own, so a reference links to the note on its page.
            var id = note.Block.Anchor!;
            var copy = _copies.GetValueOrDefault(id) + 1;
            var anchor = copy == 1 ? id : string.Create(CultureInfo.InvariantCulture, $"{id}.{copy}");
            _copies[id] = copy;
            canvas.LinkTargets[id] = anchor;
            _placedNotes[KeyOf(note.Block)] = anchor;
            AddPart(new NotePart(note, 0, note.Lines.Count, anchor), contentBottom + boxPadding, boxPadding);
        }

        foreach (var id in ids.Where(id => _notes[id].NoteLabel is not null))
        {
            canvas.LinkTargets[id] = _placedNotes[KeyOf(_notes[id])];
        }
    }

    /// <summary>Lines that print again on this page without their notes (a table's header row): no other note there has their marks.</summary>
    public void Repeat(IEnumerable<TextLine> lines) =>
        _marked.AddRange(References(lines).Where(id => _notes[id].NoteLabel is not null).Select(id => (_pageNotes.Count, id)));

    private void AddPart(NotePart part, double contentBottom, double boxPadding)
    {
        if (_carriedNotes.Count != 0)
        {
            _carriedNotes.Add(part);
            return;
        }

        var lineHeight = part.Note.Metrics.LineHeight;
        var empty = _pageNotes[^1].Count == 0;
        var overhead = empty ? NotesOverhead : 0;
        var room = (int)Math.Floor((BottomOf(_pageNotes.Count - 1) - contentBottom - overhead + Tolerance) / lineHeight);
        if (empty && contentBottom <= bodyTop + boxPadding + Tolerance && room < 1)
        {
            throw new InvalidOperationException(
                $"blocks[{part.Note.Block.Index}] footnote has lines {lineHeight / Cm:0.##} cm tall; a line does not fit on a " +
                $"page ({(bodyBottom - bodyTop - (2 * boxPadding)) / Cm:0.##} cm available).");
        }

        var count = Math.Clamp(room, 0, part.Count);
        if (count > 0)
        {
            _pageNotes[^1].Add(part with { Count = count });
            _notesHeights[^1] += overhead + (count * lineHeight);
            if (part.First == 0 && part.Note.Block.NoteLabel is not null)
            {
                _marked.Add((_pageNotes.Count, part.Note.Block.Anchor!));
            }
        }

        if (count < part.Count)
        {
            _carriedNotes.Add(part with { First = part.First + count, Count = part.Count - count });
        }
    }

    /// <summary>
    /// Writes the notes of page index <paramref name="page"/>: the rule, then each note with its number, up to the
    /// bottom of the body. In the structure they are one list after the body.
    /// </summary>
    public void Place(int page, ContainerMarks marks)
    {
        if (_pageNotes[page].Count == 0)
        {
            return;
        }

        var top = bodyBottom - _notesHeights[page] + NotesSpaceBefore;
        var ruleLeft = body.LeftOf(0, NotesRuleWidth);
        canvas.Begin(Origin.None);
        canvas.Node = null;
        canvas.Emit(new LineItem(ruleLeft, top + (NotesRuleThickness / 2), ruleLeft + NotesRuleWidth, top + (NotesRuleThickness / 2), NotesRuleThickness, textColor));
        top += NotesRuleThickness + NotesSpaceAfterRule;
        foreach (var (note, first, count, anchor) in _pageNotes[page])
        {
            var block = note.Block;
            var area = measurer.AreaOf(block);
            var (left, width) = (area.Left, area.Width);
            canvas.Begin(new Origin(LayoutBlockKind.Footnote, block.Line > 0 ? block.Line : null, [], null));
            if (first == 0)
            {
                // Each copy is a list item with its number.
                foreach (var container in block.Containers)
                {
                    marks.Forget(container);
                    structure.Forget(container);
                }

                note.Node = structure.StructureOf(block);
            }

            canvas.Node = note.Node;
            canvas.OpenLink = null;
            for (var index = first; index < first + count; index++)
            {
                var line = note.Lines[index];
                if (index == 0)
                {
                    canvas.AddCopyAnchor(new LayoutAnchor(anchor, page + 1, left + canvas.ShiftOf(page), top));
                }

                canvas.Extend(left, top, width, note.Metrics.LineHeight);
                marks.Placed(block, top, top + note.Metrics.LineHeight, top + note.Metrics.Ascent);
                canvas.PlaceLine(line, note.Metrics, block.Style.Face, block.Style.FontSize, left, top, block.Color ?? textColor, accent);
                if (line.Overflow)
                {
                    canvas.Overflow(new LayoutBox(left, top, width, note.Metrics.LineHeight), line.OverflowPath, "A word is broken because it doesn't fit the line.");
                }

                top += note.Metrics.LineHeight;
            }
        }

        canvas.Node = null;
    }

    /// <summary>A note broken into lines; its structure element is shared by its parts.</summary>
    private sealed record PageNote(TextBlock Block, IReadOnlyList<TextLine> Lines, LineMetrics Metrics)
    {
        public StructureNode? Node { get; set; }
    }

    /// <summary>Lines of a note on one page; <paramref name="Anchor"/> is the destination of this copy of the note.</summary>
    private readonly record struct NotePart(PageNote Note, int First, int Count, string Anchor);
}
