namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The marks of page notes beside endnotes, as numbers of asterisks: they start again on every page, so they follow from a
/// layout, and the next layout uses them.
/// </summary>
internal static class NoteMarks
{
    /// <summary>
    /// The marks by reference that fit the pages of a layout made with <paramref name="current"/>. With
    /// <paramref name="keep"/> no mark gets shorter: then references can't push each other back and forth between pages.
    /// </summary>
    /// <param name="placed">Each reference and each note, with its page, in order (<see cref="LaidOutDocument.PageNotes"/>).</param>
    /// <param name="labels">The label of the note of each reference: references to one note on a page share its mark.</param>
    /// <param name="current">The marks of the layout.</param>
    /// <param name="keep">Whether marks may only get longer.</param>
    public static Dictionary<string, int> Next(
        IReadOnlyList<(int Page, string Id)> placed,
        IReadOnlyDictionary<string, string> labels,
        IReadOnlyDictionary<string, int> current,
        bool keep)
    {
        var next = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var page in placed.GroupBy(note => note.Page).OrderBy(page => page.Key))
        {
            // A reference of an earlier page, whose note starts here, keeps its mark.
            var ids = page.Select(note => note.Id).Distinct(StringComparer.Ordinal).ToArray();
            var ofLabel = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids.Where(next.ContainsKey))
            {
                ofLabel.TryAdd(labels[id], next[id]);
            }

            var taken = ofLabel.Values.ToHashSet();
            foreach (var note in ids.Where(id => !next.ContainsKey(id)).GroupBy(id => labels[id], StringComparer.OrdinalIgnoreCase).ToArray())
            {
                if (!ofLabel.TryGetValue(note.Key, out var mark))
                {
                    mark = keep ? note.Max(id => current[id]) : 1;
                    while (!taken.Add(mark))
                    {
                        mark++;
                    }
                }

                foreach (var id in note)
                {
                    next[id] = mark;
                }
            }
        }

        foreach (var (id, mark) in current)
        {
            next.TryAdd(id, mark);
        }

        return next;
    }
}
