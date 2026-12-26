using System.Globalization;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// What a bound document's blocks get once all of them are known: footnote numbers and the notes, and the entries of
/// every table of contents.
/// </summary>
internal static class BookBlocks
{
    /// <summary>The id of note <paramref name="number"/>, the target of its references.</summary>
    public static string NoteId(int number) => string.Create(CultureInfo.InvariantCulture, $"fn-{number}");

    /// <summary>
    /// Numbers the footnote references in document order (a note keeps the number of its first reference), links each
    /// to its note, and puts the notes in place of each <c>:::footnotes</c> block (the notes first referenced since the
    /// previous one) and at the end (the rest), each after a divider, as a tight numbered list. Notes no reference
    /// names are left out. With <paramref name="atPageBottom"/> all notes go at the end without a divider: the layout
    /// places them at the bottom of the pages. Returns the ids of the notes.
    /// </summary>
    public static IReadOnlyCollection<string> ResolveFootnotes(
        List<DocumentBlockSpec> blocks,
        IReadOnlyList<MarkdownFootnoteNode> definitions,
        Func<MarkdownFootnoteNode, List<DocumentSpanSpec>> bind,
        bool atPageBottom = false)
    {
        var byLabel = new Dictionary<string, MarkdownFootnoteNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            byLabel.TryAdd(definition.Label, definition);
        }

        var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pending = new List<(int Number, MarkdownFootnoteNode Note)>();
        var result = new List<DocumentBlockSpec>(blocks.Count);
        foreach (var block in blocks)
        {
            if (block.Type.Equals(DocumentBlockTypes.Footnotes, StringComparison.OrdinalIgnoreCase))
            {
                result.AddRange(Notes(pending, block.Line, bind, atPageBottom));
                pending.Clear();
                continue;
            }

            // A block's own text, and a table's cells: its header row, then row by row.
            var texts = (block.Spans is null ? [] : new[] { block.Spans })
                .Concat((block.Columns ?? []).Select(column => column.HeaderSpans).OfType<List<DocumentSpanSpec>>())
                .Concat((block.CellSpans ?? []).SelectMany(row => row));
            foreach (var spans in texts.Where(spans => spans.Any(span => span.FootnoteLabel is not null)))
            {
                for (var index = 0; index < spans.Count; index++)
                {
                    if (spans[index].FootnoteLabel is not { } label || !byLabel.TryGetValue(label, out var note))
                    {
                        continue;
                    }

                    if (!numbers.TryGetValue(label, out var number))
                    {
                        number = numbers.Count + 1;
                        numbers[label] = number;
                        pending.Add((number, note));
                    }

                    spans[index] = new DocumentSpanSpec
                    {
                        Text = number.ToString(CultureInfo.InvariantCulture),
                        Bold = spans[index].Bold,
                        Italic = spans[index].Italic,
                        Superscript = true,
                        FootnoteLabel = label,
                        Link = "#" + NoteId(number),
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
        result.AddRange(Notes(pending, last, bind, atPageBottom));
        blocks.Clear();
        blocks.AddRange(result);
        return numbers.Values.Order().Select(NoteId).ToArray();
    }

    private static IEnumerable<DocumentBlockSpec> Notes(
        IReadOnlyList<(int Number, MarkdownFootnoteNode Note)> notes,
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

        var list = new DocumentListSpec
        {
            Tight = true,
            Notes = atPageBottom ? DocumentNotePlace.PageBottom : DocumentNotePlace.Flow,
            Markers = notes.Select(note => Marker(note.Number)).ToArray(),
        };
        foreach (var (number, note) in notes)
        {
            var spans = bind(note);
            var item = new DocumentContainerSpec { Kind = DocumentContainerKind.ListItem, Marker = Marker(number), List = list };
            yield return new DocumentBlockSpec
            {
                Type = DocumentBlockTypes.Paragraph,
                Text = string.Concat(spans.Select(span => span.Text)),
                Spans = spans,
                Containers = [item],
                Id = NoteId(number),
                Footnote = true,
                Line = note.LineNumber,
            };
        }
    }

    private static string Marker(int number) => string.Create(CultureInfo.InvariantCulture, $"{number}.");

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
