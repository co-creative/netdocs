using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>A piece of inline text in one face; <see cref="Link"/> is the URI it links to, if any.</summary>
internal sealed record StyledText(string Text, FontStyle Style, string? Link = null);

/// <summary>
/// A piece of a line written as one text run; <see cref="Offset"/> is relative to the line's left edge.
/// <see cref="Style"/> is the face of the piece, or <see langword="null"/> when the text was laid out in one face that
/// the caller knows (the plain-text overload of <see cref="TextLayouter.Layout(string, IFontMetrics, double, double, TextAlignment)"/>).
/// </summary>
internal sealed record TextSegment(string Text, double Offset, double Width, FontStyle? Style = null, string? Link = null);

/// <summary>One line of laid-out text; an empty line (from an explicit blank line) has no segments.</summary>
internal sealed record TextLine(IReadOnlyList<TextSegment> Segments);

/// <summary>
/// Breaks text into lines: explicit line breaks first, then greedy breaking at spaces; a word that doesn't fit breaks
/// at its last soft hyphen (U+00AD) where the part before it plus a hyphen still fits, and a word wider than the line
/// that has no such soft hyphen breaks at the character that no longer fits. Soft hyphens are invisible and take no
/// width; at a line break the line ends with <c>-</c> instead (only when the face has a hyphen).
/// <para>
/// The text is a sequence of styled spans. A word may cross spans (<c>**foo**bar</c> is one word), and each piece is
/// measured in its own face; a space takes the face of the span it is in. A line is written as one segment per run of
/// the same face and link, spaces included, except justified lines, which are written word by word (each word followed
/// by its space) with the extra space distributed between the words, never inside a word. The last line of a paragraph
/// (and of each explicit line) stays left-aligned when justified.
/// </para>
/// </summary>
internal static class TextLayouter
{
    private const double Tolerance = 1e-6;
    private const char SoftHyphen = '­';
    private const string Hyphen = "-";

    /// <summary>Lays out plain text in one face; the segments carry no style.</summary>
    public static IReadOnlyList<TextLine> Layout(
        string text,
        IFontMetrics font,
        double fontSize,
        double width,
        TextAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);

        var lines = Layout([new StyledText(text, FontStyle.Regular)], _ => font, fontSize, width, alignment);
        return lines
            .Select(line => new TextLine(line.Segments.Select(segment => segment with { Style = null }).ToArray()))
            .ToArray();
    }

    /// <summary>Lays out styled spans; <paramref name="fonts"/> gives the metrics of each face.</summary>
    public static IReadOnlyList<TextLine> Layout(
        IReadOnlyList<StyledText> spans,
        Func<FontStyle, IFontMetrics> fonts,
        double fontSize,
        double width,
        TextAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(fonts);

        var measure = new Measure(fonts, fontSize);
        var lines = new List<TextLine>();
        foreach (var explicitLine in SplitExplicitLines(spans))
        {
            var words = SplitWords(explicitLine);
            if (words.Count == 0)
            {
                lines.Add(new TextLine([]));
                continue;
            }

            var brokenLines = BreakIntoLines(words, measure, width);
            for (var i = 0; i < brokenLines.Count; i++)
            {
                var isLast = i == brokenLines.Count - 1;
                lines.Add(Align(brokenLines[i], measure, width, alignment, isLast));
            }
        }

        return lines;
    }

    // The spans of every explicit line (split at '\n'), tabs as spaces.
    private static List<List<StyledText>> SplitExplicitLines(IReadOnlyList<StyledText> spans)
    {
        var lines = new List<List<StyledText>> { new() };
        foreach (var span in spans)
        {
            var text = span.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\t', ' ');
            var parts = text.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    lines.Add([]);
                }

                if (parts[i].Length != 0)
                {
                    lines[^1].Add(span with { Text = parts[i] });
                }
            }
        }

        return lines;
    }

    // The words of one explicit line, each with the face of the space after it; a word of soft hyphens only is no word.
    private static List<Word> SplitWords(List<StyledText> spans)
    {
        var words = new List<Word>();
        var pieces = new List<StyledText>();
        var piece = new StringBuilder();
        StyledText? pieceSpan = null;

        void EndPiece()
        {
            if (piece.Length != 0)
            {
                pieces.Add(pieceSpan! with { Text = piece.ToString() });
                piece.Clear();
            }
        }

        void EndWord(StyledText? gap)
        {
            EndPiece();
            if (pieces.Count != 0 && pieces.Any(p => Visible(p.Text).Length != 0))
            {
                words.Add(new Word([.. pieces], gap));
            }
            else if (gap is not null && words.Count != 0 && words[^1].Gap is null)
            {
                words[^1] = words[^1] with { Gap = gap };
            }

            pieces.Clear();
        }

        foreach (var span in spans)
        {
            EndPiece();
            pieceSpan = span;
            foreach (var c in span.Text)
            {
                if (c == ' ')
                {
                    if (piece.Length != 0 || pieces.Count != 0)
                    {
                        EndWord(span with { Text = " " });
                    }
                    else if (words.Count != 0 && words[^1].Gap is null)
                    {
                        words[^1] = words[^1] with { Gap = span with { Text = " " } };
                    }

                    continue;
                }

                piece.Append(c);
            }
        }

        EndWord(null);
        return words;
    }

    private static List<List<Word>> BreakIntoLines(List<Word> words, Measure measure, double width)
    {
        var lines = new List<List<Word>>();
        var current = new List<Word>();
        var currentWidth = 0d;

        foreach (var word in words)
        {
            var rest = word;
            while (true)
            {
                var visible = rest.Visible();
                var restWidth = measure.Width(visible.Pieces);
                var leading = current.Count != 0 ? measure.GapWidth(current[^1]) : 0;
                if (currentWidth + leading + restWidth <= width + Tolerance)
                {
                    current.Add(visible);
                    currentWidth += leading + restWidth;
                    break;
                }

                // Break at the last soft hyphen whose part plus a hyphen still fits on this line.
                if (TrySplitAtSoftHyphen(rest, width - currentWidth - leading, measure) is var (head, tail))
                {
                    current.Add(head);
                    lines.Add(current);
                    current = [];
                    currentWidth = 0;
                    rest = tail;
                    continue;
                }

                if (current.Count != 0)
                {
                    lines.Add(current);
                    current = [];
                    currentWidth = 0;
                    continue;
                }

                // A word wider than the line without a usable soft hyphen: break it at the character that no longer fits.
                var pieces = BreakWord(visible, measure, width);
                for (var i = 0; i < pieces.Count - 1; i++)
                {
                    lines.Add([pieces[i]]);
                }

                current.Add(pieces[^1]);
                currentWidth = measure.Width(pieces[^1].Pieces);
                break;
            }
        }

        if (current.Count != 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    /// <summary>
    /// The visible part before the last soft hyphen of <paramref name="word"/> that fits in <paramref name="available"/>
    /// points with a hyphen added (in the face of the text before it), and the word after it (soft hyphens kept); null
    /// when no soft hyphen with text on both sides fits.
    /// </summary>
    private static (Word Head, Word Tail)? TrySplitAtSoftHyphen(Word word, double available, Measure measure)
    {
        var raw = word.Text();
        for (var index = raw.LastIndexOf(SoftHyphen); index > 0; index = raw.LastIndexOf(SoftHyphen, index - 1))
        {
            var head = word.Slice(0, index).Visible();
            var tail = word.Slice(index + 1, raw.Length) with { Gap = word.Gap };
            if (head.Pieces.Count == 0 || tail.Visible().Pieces.Count == 0)
            {
                continue;
            }

            var last = head.Pieces[^1];
            var font = measure.Font(last.Style);
            if (!font.CanRender('-'))
            {
                continue;
            }

            var hyphenated = new Word([.. head.Pieces.SkipLast(1), last with { Text = last.Text + Hyphen }], null);
            if (measure.Width(hyphenated.Pieces) <= available + Tolerance)
            {
                return (hyphenated, tail);
            }
        }

        return null;
    }

    private static string Visible(string text)
    {
        return text.Contains(SoftHyphen, StringComparison.Ordinal)
            ? text.Replace(SoftHyphen.ToString(), string.Empty, StringComparison.Ordinal)
            : text;
    }

    private static List<Word> BreakWord(Word word, Measure measure, double width)
    {
        var lines = new List<Word>();
        var pieces = new List<StyledText>();
        var piece = new StringBuilder();
        var lineWidth = 0d;

        foreach (var span in word.Pieces)
        {
            var font = measure.Font(span.Style);

            // By code point, so a character outside the BMP (a surrogate pair) is never split.
            var rest = span.Text.AsSpan();
            while (!rest.IsEmpty)
            {
                Rune.DecodeFromUtf16(rest, out var rune, out var length);
                var characterWidth = font.GetAdvanceWidth(rune.Value) * measure.FontSize;
                if ((piece.Length != 0 || pieces.Count != 0) && lineWidth + characterWidth > width + Tolerance)
                {
                    if (piece.Length != 0)
                    {
                        pieces.Add(span with { Text = piece.ToString() });
                        piece.Clear();
                    }

                    lines.Add(new Word([.. pieces], null));
                    pieces.Clear();
                    lineWidth = 0;
                }

                piece.Append(rest[..length]);
                rest = rest[length..];
                lineWidth += characterWidth;
            }

            if (piece.Length != 0)
            {
                pieces.Add(span with { Text = piece.ToString() });
                piece.Clear();
            }
        }

        lines.Add(new Word([.. pieces], word.Gap));
        return lines;
    }

    private static TextLine Align(List<Word> words, Measure measure, double width, TextAlignment alignment, bool isLastLine)
    {
        if (alignment == TextAlignment.Justify && !isLastLine && words.Count > 1)
        {
            return Justify(words, measure, width);
        }

        // One segment per run of the same face and link, spaces included.
        var runs = new List<StyledText>();
        for (var i = 0; i < words.Count; i++)
        {
            foreach (var piece in words[i].Pieces)
            {
                Append(runs, piece);
            }

            if (i < words.Count - 1)
            {
                Append(runs, words[i].Gap!);
            }
        }

        var textWidth = measure.Width(runs);
        var free = Math.Max(0, width - textWidth);
        var offset = alignment switch
        {
            TextAlignment.Center => free / 2,
            TextAlignment.Right => free,
            _ => 0
        };

        var segments = new List<TextSegment>(runs.Count);
        foreach (var run in runs)
        {
            var runWidth = measure.Width(run);
            segments.Add(new TextSegment(run.Text, offset, runWidth, run.Style, run.Link));
            offset += runWidth;
        }

        return new TextLine(segments);
    }

    private static TextLine Justify(List<Word> words, Measure measure, double width)
    {
        var textWidth = 0d;
        for (var i = 0; i < words.Count; i++)
        {
            textWidth += measure.Width(words[i].Pieces) + (i < words.Count - 1 ? measure.GapWidth(words[i]) : 0);
        }

        var extra = Math.Max(0, width - textWidth) / (words.Count - 1);
        var segments = new List<TextSegment>();
        var offset = 0d;

        for (var i = 0; i < words.Count; i++)
        {
            // The word's runs, then its space: in its last run when the face and link match, else as a run of its own.
            var runs = new List<StyledText>();
            foreach (var piece in words[i].Pieces)
            {
                Append(runs, piece);
            }

            var isLastWord = i == words.Count - 1;
            if (!isLastWord)
            {
                Append(runs, words[i].Gap!);
            }

            foreach (var run in runs)
            {
                var runWidth = measure.Width(run);
                segments.Add(new TextSegment(run.Text, offset, runWidth, run.Style, run.Link));
                offset += runWidth;
            }

            offset += isLastWord ? 0 : extra;
        }

        return new TextLine(segments);
    }

    private static void Append(List<StyledText> runs, StyledText piece)
    {
        if (runs.Count != 0 && runs[^1].Style == piece.Style && runs[^1].Link == piece.Link)
        {
            runs[^1] = runs[^1] with { Text = runs[^1].Text + piece.Text };
        }
        else
        {
            runs.Add(piece);
        }
    }

    /// <summary>A word: pieces in their faces, and the space after it (null at the end of an explicit line).</summary>
    private sealed record Word(IReadOnlyList<StyledText> Pieces, StyledText? Gap)
    {
        public string Text() => string.Concat(Pieces.Select(piece => piece.Text));

        /// <summary>The word without soft hyphens (and without pieces that become empty).</summary>
        public Word Visible() =>
            this with { Pieces = Pieces.Select(p => p with { Text = TextLayouter.Visible(p.Text) }).Where(p => p.Text.Length != 0).ToArray() };

        /// <summary>The characters from <paramref name="start"/> to <paramref name="end"/> of <see cref="Text"/>.</summary>
        public Word Slice(int start, int end)
        {
            var pieces = new List<StyledText>();
            var position = 0;
            foreach (var piece in Pieces)
            {
                var from = Math.Max(start, position);
                var to = Math.Min(end, position + piece.Text.Length);
                if (from < to)
                {
                    pieces.Add(piece with { Text = piece.Text[(from - position)..(to - position)] });
                }

                position += piece.Text.Length;
            }

            return new Word(pieces, null);
        }
    }

    private sealed class Measure(Func<FontStyle, IFontMetrics> fonts, double fontSize)
    {
        private readonly Dictionary<FontStyle, IFontMetrics> _fonts = [];

        public double FontSize { get; } = fontSize;

        public IFontMetrics Font(FontStyle style)
        {
            if (!_fonts.TryGetValue(style, out var font))
            {
                font = fonts(style);
                _fonts[style] = font;
            }

            return font;
        }

        public double Width(StyledText piece) => Font(piece.Style).MeasureWidth(piece.Text, FontSize);

        public double Width(IEnumerable<StyledText> pieces) => pieces.Sum(Width);

        public double GapWidth(Word word) => word.Gap is { } gap ? Width(gap) : 0;
    }
}
