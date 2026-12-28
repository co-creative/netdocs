using System.Globalization;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// What a bound document's blocks get once all of them are known: footnote numbers and the notes, and the entries of
/// every table of contents.
/// </summary>
internal static class BookBlocks
{
    /// <summary>What the label of a page note starts with (<c>page.footnotes: marked</c>), and its mark.</summary>
    private const char Mark = '*';

    /// <summary>The id of note <paramref name="number"/>, the target of its references.</summary>
    public static string NoteId(int number) => string.Create(CultureInfo.InvariantCulture, $"fn-{number}");

    /// <summary>
    /// Numbers the footnote references in document order (a note keeps the number of its first reference), links each
    /// to its note, and puts the notes in place of each <c>:::footnotes</c> block (the notes first referenced since the
    /// previous one) and at the end (the rest), each after a divider, as a tight numbered list. Notes no reference
    /// names are left out. Notes for the bottom of the page (<paramref name="place"/>) go at the end without a divider: the
    /// layout places them. Beside endnotes they have marks instead of numbers, and there is a note for every reference, since
    /// its mark depends on the page (<see cref="WithMarks"/>). Returns the ids of the notes.
    /// </summary>
    public static IReadOnlyCollection<string> ResolveFootnotes(
        List<DocumentBlockSpec> blocks,
        IReadOnlyList<MarkdownFootnoteNode> definitions,
        Func<MarkdownFootnoteNode, List<DocumentSpanSpec>> bind,
        DocumentFootnotes place = DocumentFootnotes.End)
    {
        var byLabel = new Dictionary<string, MarkdownFootnoteNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            byLabel.TryAdd(definition.Label, definition);
        }

        var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pending = new List<Note>();

        // The page notes beside endnotes: the text of each, and a note for every reference.
        var markedTexts = new Dictionary<string, List<DocumentSpanSpec>>(StringComparer.OrdinalIgnoreCase);
        var pageNotes = new List<Note>();
        var result = new List<DocumentBlockSpec>(blocks.Count);
        foreach (var block in blocks)
        {
            if (block.Type.Equals(DocumentBlockTypes.Footnotes, StringComparison.OrdinalIgnoreCase))
            {
                result.AddRange(Notes(pending, block.Line, bind, place == DocumentFootnotes.Page));
                pending.Clear();
                continue;
            }

            foreach (var spans in Texts(block).Where(spans => spans.Any(span => span.FootnoteLabel is not null)))
            {
                Resolve(spans);

                // A heading's text names it in the table of contents, the running header and its id: without the number.
                if (ReferenceEquals(spans, block.Spans))
                {
                    var heading = block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase);
                    block.Text = string.Concat(spans.Where(span => !heading || span.FootnoteLabel is null).Select(span => span.Text));
                }
            }

            result.Add(block);
        }

        var last = blocks.Count == 0 ? 0 : blocks[^1].Line;
        result.AddRange(Notes(pending, last, bind, place == DocumentFootnotes.Page));
        result.AddRange(Notes(pageNotes, last, bind, atPageBottom: true));
        blocks.Clear();
        blocks.AddRange(result);
        return [.. numbers.Values.Order().Select(NoteId), .. pageNotes.Select(note => note.Id)];

        void Resolve(List<DocumentSpanSpec> spans)
        {
            for (var index = 0; index < spans.Count; index++)
            {
                if (spans[index].FootnoteLabel is not { } label || !byLabel.TryGetValue(label, out var note))
                {
                    continue;
                }

                var reference = place == DocumentFootnotes.Marked && IsMarked(label) ? MarkOf(label, note) : NumberOf(label, note);
                spans[index] = new DocumentSpanSpec
                {
                    Text = reference.Text,
                    Bold = spans[index].Bold,
                    Italic = spans[index].Italic,
                    Superscript = true,
                    FootnoteLabel = label,
                    Link = "#" + reference.Id,
                };

                // Two references in a row read as one number without a comma between them.
                if (index > 0 && spans[index - 1].FootnoteLabel is not null)
                {
                    spans.Insert(index, new DocumentSpanSpec
                    {
                        Text = ",",
                        Bold = spans[index].Bold,
                        Italic = spans[index].Italic,
                        Superscript = true,
                        FootnoteLabel = string.Empty,
                    });
                    index++;
                }
            }
        }

        Note NumberOf(string label, MarkdownFootnoteNode definition)
        {
            var known = numbers.TryGetValue(label, out var number);
            if (!known)
            {
                number = numbers.Count + 1;
                numbers[label] = number;
            }

            var text = number.ToString(CultureInfo.InvariantCulture);
            var note = new Note(text, text + ".", NoteId(number), definition);
            if (!known)
            {
                pending.Add(note);
            }

            return note;
        }

        Note MarkOf(string label, MarkdownFootnoteNode definition)
        {
            // The endnotes a page note refers to are numbered where the text first refers to it.
            if (!markedTexts.TryGetValue(label, out var text))
            {
                text = bind(definition);
                markedTexts[label] = text;
                Resolve(text);
            }

            var id = string.Create(CultureInfo.InvariantCulture, $"fn-mark-{pageNotes.Count + 1}");
            var note = new Note(MarkText(1), MarkText(1), id, definition) { Spans = text, Label = definition.Label };
            pageNotes.Add(note);
            return note;
        }
    }

    /// <summary>Whether a note with this label is a page note with <c>page.footnotes: marked</c>.</summary>
    public static bool IsMarked(string label) => label[0] == Mark;

    private static string MarkText(int count) => new(Mark, count);

    // The texts of a block that can refer to notes: its own, and a table's cells (its header row, then row by row).
    private static IEnumerable<List<DocumentSpanSpec>> Texts(DocumentBlockSpec block) =>
        (block.Spans is null ? [] : new[] { block.Spans })
            .Concat((block.Columns ?? []).Select(column => column.HeaderSpans).OfType<List<DocumentSpanSpec>>())
            .Concat((block.CellSpans ?? []).SelectMany(row => row));

    /// <summary>
    /// The blocks with the marks of <paramref name="marks"/> (numbers of asterisks by note id) on the page notes and their
    /// references. The given blocks don't change, so one document can be laid out more than once.
    /// </summary>
    public static IReadOnlyList<DocumentBlockSpec> WithMarks(IReadOnlyList<DocumentBlockSpec> blocks, IReadOnlyDictionary<string, int> marks)
    {
        var list = NoteList(marks.Values.Distinct().Order().Select(MarkText), atPageBottom: true);
        return blocks.Select(Marked).ToArray();

        DocumentBlockSpec Marked(DocumentBlockSpec block)
        {
            if (block.FootnoteLabel is not null)
            {
                var note = block.Clone();
                note.Containers = [NoteItem(MarkText(marks[block.Id!]), list)];
                return note;
            }

            if (!Texts(block).Any(spans => spans.Any(span => MarkOf(span) is not null)))
            {
                return block;
            }

            var copy = block.Clone();
            copy.Spans = block.Spans is null ? null : MarkedSpans(block.Spans);
            copy.CellSpans = block.CellSpans?.Select(row => row.Select(MarkedSpans).ToList()).ToList();
            copy.Columns = block.Columns?.Select(column =>
            {
                var header = column.Clone();
                header.HeaderSpans = column.HeaderSpans is null ? null : MarkedSpans(column.HeaderSpans);
                return header;
            }).ToList();
            return copy;
        }

        int? MarkOf(DocumentSpanSpec span) =>
            span is { FootnoteLabel: not null, Link: ['#', ..] link } && marks.TryGetValue(link[1..], out var mark) ? mark : null;

        List<DocumentSpanSpec> MarkedSpans(List<DocumentSpanSpec> spans) => spans.Select(span => MarkOf(span) is { } mark
            ? new DocumentSpanSpec { Text = MarkText(mark), Bold = span.Bold, Italic = span.Italic, Superscript = true, FootnoteLabel = span.FootnoteLabel, Link = span.Link }
            : span).ToList();
    }

    private static DocumentListSpec NoteList(IEnumerable<string> markers, bool atPageBottom) => new()
    {
        Tight = true,
        Notes = atPageBottom ? DocumentNotePlace.PageBottom : DocumentNotePlace.Flow,
        Markers = markers.ToArray(),
    };

    private static DocumentContainerSpec NoteItem(string marker, DocumentListSpec list) =>
        new() { Kind = DocumentContainerKind.ListItem, Marker = marker, List = list };

    /// <summary>A note with the text of its references, the marker of its list item and its id.</summary>
    private sealed record Note(string Text, string Marker, string Id, MarkdownFootnoteNode Definition)
    {
        /// <summary>For a page note beside endnotes: its text, shared by the notes of all references to it.</summary>
        public List<DocumentSpanSpec>? Spans { get; init; }

        /// <summary>For a page note beside endnotes: its label.</summary>
        public string? Label { get; init; }
    }

    private static IEnumerable<DocumentBlockSpec> Notes(
        IReadOnlyList<Note> notes,
        int line,
        Func<MarkdownFootnoteNode, List<DocumentSpanSpec>> bind,
        bool atPageBottom)
    {
        if (notes.Count == 0)
        {
            yield break;
        }

        if (!atPageBottom)
        {
            yield return new DocumentBlockSpec { Type = DocumentBlockTypes.Divider, Line = line, Look = DocumentStyleSpec.Empty };
        }

        var list = NoteList(notes.Select(note => note.Marker), atPageBottom);
        foreach (var note in notes)
        {
            var spans = note.Spans ?? bind(note.Definition);
            yield return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Paragraph,
                Text = string.Concat(spans.Select(span => span.Text)),
                Spans = spans,
                Containers = [NoteItem(note.Marker, list)],
                Id = note.Id,
                Footnote = true,
                FootnoteLabel = note.Label,
                Line = note.Definition.LineNumber,
            };
        }
    }

    /// <summary>Gives every table of contents the headings after it, up to its level (<see cref="DocumentBlockSpec.Level"/>).</summary>
    public static void FillTablesOfContents(IReadOnlyList<DocumentBlockSpec> blocks)
    {
        for (var index = 0; index < blocks.Count; index++)
        {
            var toc = blocks[index];
            if (!toc.Type.Equals(DocumentBlockTypes.Toc, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var levels = toc.Level ?? DefaultTocLevels;
            toc.TocEntries = blocks
                .Skip(index + 1)
                .Where(block => block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase) &&
                                block.Level <= levels && block.Id is not null && block.LeftCm is null)
                .Select(block => new DocumentTocEntrySpec(block.Level ?? 1, (block.Text ?? string.Empty).Trim(), block.Id!))
                .ToList();
        }
    }

    /// <summary>The heading levels a <c>:::toc</c> without <c>levels</c> lists.</summary>
    public const int DefaultTocLevels = 3;
}
