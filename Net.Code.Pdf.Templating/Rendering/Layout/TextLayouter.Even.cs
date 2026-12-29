using Net.Code.Pdf.Templating.Rendering.Hyphenation;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Line breaking for even spaces in justified text (<c>evenSpacing</c>): the breaks of a paragraph are chosen together, so
/// that the sum over its lines of the squared stretch per space is the smallest, with a cost for each hyphen. The last line
/// isn't stretched and costs nothing. The rules for hyphens are those of filling line by line.
/// </summary>
internal static partial class TextLayouter
{
    /// <summary>What a hyphen costs: as much as a line whose spaces are each stretched by this part of the font size.</summary>
    private const double HyphenStretch = 0.25;

    /// <summary>
    /// The lines with the most even spaces; null when no choice of breaks fits every line (a word wider than the line),
    /// so that filling line by line has to break a word anywhere.
    /// </summary>
    private static BrokenLines? BreakEvenly(List<Word> words, Measure measure, double fullWidth, double firstLineIndent, Hyphenator? hyphenator)
    {
        // The last word stays whole, unless the template itself allows a break in it.
        var hyphenated = new Word[words.Count];
        var starts = new List<LineStart>(words.Count + 1);
        for (var i = 0; i < words.Count; i++)
        {
            starts.Add(new LineStart(i, 0, false, 0, 0));
            var automatic = i < words.Count - 1 && hyphenator is not null ? Hyphenate(words[i], hyphenator) : null;
            hyphenated[i] = automatic ?? words[i];
            if (!hyphenated[i].HasSoftHyphen())
            {
                continue;
            }

            var raw = hyphenated[i].Text();
            for (var index = raw.IndexOf(SoftHyphen); index >= 0; index = raw.IndexOf(SoftHyphen, index + 1))
            {
                if (index > 0 && SplitAt(hyphenated[i], index, measure) is var (head, tail))
                {
                    starts.Add(new LineStart(i, index + 1, automatic is not null, measure.Width(head), measure.Width(tail.Visible())));
                }
            }
        }

        starts.Add(new LineStart(words.Count, 0, false, 0, 0));

        // The width of every word, and of all words and spaces before it.
        var wordWidths = new double[words.Count];
        var before = new double[words.Count + 1];
        for (var i = 0; i < words.Count; i++)
        {
            wordWidths[i] = measure.Width(words[i].Visible());
            before[i + 1] = before[i] + wordWidths[i] + measure.GapWidth(words[i]);
        }

        // The cheapest way to every place a line can start, by how many lines in a row before it end in a hyphen.
        var hyphenCost = HyphenStretch * measure.FontSize * HyphenStretch * measure.FontSize;
        var best = new Choice[starts.Count, MaximumHyphenatedLines + 1];
        for (var end = 0; end < starts.Count; end++)
        {
            for (var hyphens = 0; hyphens <= MaximumHyphenatedLines; hyphens++)
            {
                best[end, hyphens] = new Choice(end == 0 && hyphens == 0 ? 0 : double.PositiveInfinity, -1, 0);
            }
        }

        for (var end = 1; end < starts.Count; end++)
        {
            for (var start = end - 1; start >= 0; start--)
            {
                var available = start == 0 ? fullWidth - firstLineIndent : fullWidth;
                var (width, spaces) = LineOf(starts[start], starts[end]);
                if (width > fullWidth + Tolerance)
                {
                    // A line that starts earlier is wider still.
                    break;
                }

                if (width > available + Tolerance)
                {
                    continue;
                }

                // A line of one word can't stretch: what it lacks counts as one space.
                var stretch = end == starts.Count - 1 ? 0 : Math.Max(0, available - width) / Math.Max(1, spaces);
                var hyphen = starts[end].Offset > 0;
                var cost = (stretch * stretch) + (hyphen ? hyphenCost : 0);
                for (var hyphens = 0; hyphens <= MaximumHyphenatedLines; hyphens++)
                {
                    if (double.IsPositiveInfinity(best[start, hyphens].Cost) || (starts[end].Automatic && hyphens == MaximumHyphenatedLines))
                    {
                        continue;
                    }

                    // On a tie the line that starts earlier wins, so the same text always breaks the same way.
                    var after = hyphen ? Math.Min(hyphens + 1, MaximumHyphenatedLines) : 0;
                    if (best[start, hyphens].Cost + cost <= best[end, after].Cost)
                    {
                        best[end, after] = new Choice(best[start, hyphens].Cost + cost, start, hyphens);
                    }
                }
            }
        }

        var last = starts.Count - 1;
        if (double.IsPositiveInfinity(best[last, 0].Cost))
        {
            return null;
        }

        // From the last line to the first.
        var breaks = new List<(int Start, int End)>();
        for (var (end, hyphens) = (last, 0); end > 0;)
        {
            var choice = best[end, hyphens];
            breaks.Add((choice.Start, end));
            (end, hyphens) = (choice.Start, choice.Hyphens);
        }

        var lines = measure.Workspace.Broken;
        lines.Clear();
        for (var i = breaks.Count - 1; i >= 0; i--)
        {
            foreach (var word in WordsOf(starts[breaks[i].Start], starts[breaks[i].End]))
            {
                lines.Add(word);
            }

            lines.EndLine();
        }

        return lines;

        // The width of the line between two places, and its spaces.
        (double Width, int Spaces) LineOf(LineStart start, LineStart end)
        {
            var lastWord = end.Offset > 0 ? end.Word : end.Word - 1;
            if (start.Word == lastWord && end.Offset > 0 && start.Offset > 0)
            {
                return (measure.Width(WordsOf(start, end)[0]), 0);
            }

            var lastWidth = end.Offset > 0 ? end.HeadWidth : wordWidths[lastWord];
            var firstWidth = start.Offset > 0 ? start.TailWidth : wordWidths[start.Word];
            return start.Word == lastWord
                ? (end.Offset > 0 ? lastWidth : firstWidth, 0)
                : (firstWidth + measure.GapWidth(words[start.Word]) + (before[lastWord] - before[start.Word + 1]) + lastWidth, lastWord - start.Word);
        }

        List<Word> WordsOf(LineStart start, LineStart end)
        {
            var line = new List<Word>();
            for (var i = start.Word; i < end.Word || (i == end.Word && end.Offset > 0); i++)
            {
                var from = i == start.Word ? start.Offset : 0;
                var word = from > 0 ? hyphenated[i].Slice(from, hyphenated[i].Length) with { Gap = words[i].Gap } : hyphenated[i];
                line.Add(i == end.Word ? SplitAt(word, end.Offset - 1 - from, measure)!.Value.Head : word.Visible());
            }

            return line;
        }
    }

    /// <summary>
    /// A place where a line can start: before a word, or after its soft hyphen at <paramref name="Offset"/> - 1, with the
    /// width of the word before it (with a hyphen) and after it.
    /// </summary>
    private readonly record struct LineStart(int Word, int Offset, bool Automatic, double HeadWidth, double TailWidth);

    /// <summary>The cheapest way to a place: its cost, where its last line starts and the hyphens in a row before that line.</summary>
    private readonly record struct Choice(double Cost, int Start, int Hyphens);
}
