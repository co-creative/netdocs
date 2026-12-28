using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>A piece of inline text in one face; <see cref="Link"/> is the URI it links to, if any.</summary>
internal sealed record StyledText(string Text, FontStyle Style, string? Link = null)
{
    /// <summary>The ranges of <see cref="Text"/> bound from placeholders; they never change how the text is laid out.</summary>
    public IReadOnlyList<SourceSegment> Segments { get; init; } = [];

    /// <summary>Set smaller and raised (a footnote reference): see <see cref="TextLayouter.Superscript"/>.</summary>
    public bool Superscript { get; init; }

    /// <summary>The characters <paramref name="start"/> to <paramref name="end"/>, with their segments.</summary>
    public StyledText Slice(int start, int end)
    {
        if (start == 0 && end == Text.Length && Segments.Count == 0)
        {
            return this;
        }

        // Most slices of one character are the space between two words.
        var text = end - start == 1 && Text[start] == ' ' ? " " : Text[start..end];
        return this with { Text = text, Segments = SourceSegments.Slice(Segments, start, end) };
    }
}

/// <summary>
/// A piece of a line written as one text run; <see cref="Offset"/> is relative to the line's left edge.
/// <see cref="Style"/> is the face of the piece, or <see langword="null"/> when the text was laid out in one face that
/// the caller knows (the plain-text overload of <see cref="TextLayouter.Layout(string, IFontMetrics, double, double, TextAlignment)"/>).
/// </summary>
internal sealed record TextSegment(string Text, double Offset, double Width, FontStyle? Style = null, string? Link = null)
{
    /// <summary>The ranges of <see cref="Text"/> bound from placeholders.</summary>
    public IReadOnlyList<SourceSegment> Sources { get; init; } = [];

    /// <summary>Set smaller and raised, as <see cref="StyledText.Superscript"/>.</summary>
    public bool Superscript { get; init; }

    public static TextSegment Of(StyledText run, double offset, double width) =>
        new(run.Text, offset, width, run.Style, run.Link) { Sources = run.Segments, Superscript = run.Superscript };
}

/// <summary>One line of laid-out text; an empty line (from an explicit blank line) has no segments.</summary>
internal sealed record TextLine(IReadOnlyList<TextSegment> Segments)
{
    /// <summary>
    /// Whether the line overflows: it ends in a word broken because it didn't fit, or it is wider than the width
    /// (a glyph wider than the line). Layout is the same either way; the flag only reports it.
    /// </summary>
    public bool Overflow { get; init; }

    /// <summary>The data path of the broken word, when it came from a placeholder.</summary>
    public string? OverflowPath { get; init; }
}

/// <summary>
/// Breaks text into lines: explicit line breaks first, then greedy breaking at spaces; a word that doesn't fit breaks
/// at its last soft hyphen (U+00AD) where the part before it plus a hyphen still fits, and a word wider than the line
/// that has no such soft hyphen breaks at the character that no longer fits. Soft hyphens are invisible and take no
/// width; at a line break the line ends with <c>-</c> instead (only when the face has a hyphen). With a hyphenator, a word
/// that doesn't fit gets soft hyphens where its language allows a break.
/// <para>
/// The text is a sequence of styled spans. A word may cross spans (<c>**foo**bar</c> is one word), and each piece is
/// measured in its own face; a space takes the face of the span it is in. A line is written as one segment per run of
/// the same face and link, spaces included, except justified lines, which are written word by word (each word followed
/// by its space) with the extra space distributed between the words, never inside a word. The last line of a paragraph
/// (and of each explicit line) stays left-aligned when justified.
/// </para>
/// </summary>
internal static partial class TextLayouter
{
    /// <summary>
    /// The size of superscript text and how far it is raised, relative to the size of the text around it. The mark of a page
    /// note stays as it is: an asterisk is small and raised by itself.
    /// </summary>
    public static (double Scale, double Rise) Superscript(string text) => text.AsSpan().ContainsAnyExcept('*') ? (0.65, 0.35) : (1, 0);

    /// <summary>The most lines in a row that end in an automatic hyphen.</summary>
    public const int MaximumHyphenatedLines = 3;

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

    /// <summary>
    /// Lays out styled spans; <paramref name="fonts"/> gives the metrics of each face. The first line is
    /// <paramref name="firstLineIndent"/> narrower and its segments start that far in (a book paragraph's indent).
    /// With <paramref name="fallback"/>, a character its face has no glyph for is set in the face it returns
    /// (<see cref="SplitByFace"/>). With <paramref name="hyphenator"/>, words that don't fit break where it allows.
    /// With <paramref name="evenSpacing"/>, the breaks of justified text are chosen together, for even spaces.
    /// </summary>
    public static IReadOnlyList<TextLine> Layout(
        IReadOnlyList<StyledText> spans,
        Func<FontStyle, IFontMetrics> fonts,
        double fontSize,
        double width,
        TextAlignment alignment,
        double firstLineIndent = 0,
        Func<FontStyle, int, FontStyle?>? fallback = null,
        Hyphenator? hyphenator = null,
        bool evenSpacing = false)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(fonts);

        if (fallback is not null)
        {
            spans = SplitByFace(spans, fonts, fallback);
        }

        var measure = new Measure(fonts, fontSize);
        var lines = new List<TextLine>();
        var indent = Math.Clamp(firstLineIndent, 0, width / 2);
        var broken = new Dictionary<int, string?>();
        foreach (var explicitLine in SplitExplicitLines(spans))
        {
            var first = lines.Count == 0 && indent > 0;
            var words = SplitWords(explicitLine);
            if (words.Count == 0)
            {
                lines.Add(new TextLine([]));
                continue;
            }

            broken.Clear();
            var brokenLines = (evenSpacing && alignment == TextAlignment.Justify ? BreakEvenly(words, measure, width, first ? indent : 0, hyphenator) : null) ??
                BreakIntoLines(words, measure, width, broken, first ? indent : 0, hyphenator);
            for (var i = 0; i < brokenLines.Count; i++)
            {
                var isLast = i == brokenLines.Count - 1;
                var shift = first && i == 0 ? indent : 0;
                var line = Align(brokenLines[i], measure, width - shift, alignment, isLast);
                if (shift > 0)
                {
                    line = line with { Segments = line.Segments.Select(segment => segment with { Offset = segment.Offset + shift }).ToArray() };
                }

                if (broken.TryGetValue(i, out var path))
                {
                    line = line with { Overflow = true, OverflowPath = path };
                }

                lines.Add(line);
            }
        }

        return lines;
    }

    // The spans of every explicit line (split at '\n'), tabs as spaces.
    /// <summary>
    /// Splits each span where a character its face has no glyph for is set in the face <paramref name="fallback"/>
    /// returns (a fallback font); a character no face has stays, and measuring it fails. Characters that are never
    /// drawn (<see cref="IsInvisible"/>) stay in the span's face. A span its face covers is kept as it is.
    /// </summary>
    public static IReadOnlyList<StyledText> SplitByFace(
        IReadOnlyList<StyledText> spans,
        Func<FontStyle, IFontMetrics> fonts,
        Func<FontStyle, int, FontStyle?> fallback)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(fallback);

        List<StyledText>? result = null;
        for (var index = 0; index < spans.Count; index++)
        {
            var span = spans[index];
            var pieces = SplitSpanByFace(span, fonts(span.Style), fallback);
            if (pieces is null)
            {
                result?.Add(span);
                continue;
            }

            result ??= [.. spans.Take(index)];
            result.AddRange(pieces);
        }

        return result ?? spans;
    }

    // The pieces of one span by face, or null when its face writes every character.
    private static List<StyledText>? SplitSpanByFace(StyledText span, IFontMetrics font, Func<FontStyle, int, FontStyle?> fallback)
    {
        List<StyledText>? pieces = null;
        var start = 0;
        var face = span.Style;
        var position = 0;
        foreach (var rune in span.Text.EnumerateRunes())
        {
            var target = IsInvisible(rune.Value) || font.CanRender(rune.Value)
                ? span.Style
                : fallback(span.Style, rune.Value) ?? span.Style;
            if (target != face)
            {
                pieces ??= [];
                if (position > start)
                {
                    pieces.Add(span.Slice(start, position) with { Style = face });
                }

                start = position;
                face = target;
            }

            position += rune.Utf16SequenceLength;
        }

        if (pieces is null)
        {
            return null;
        }

        if (position > start)
        {
            pieces.Add(span.Slice(start, position) with { Style = face });
        }

        return pieces;
    }

    /// <summary>
    /// A text in one face as runs by face, each with its offset from the start of the text and its width: one run
    /// when the document has no fallback fonts or the face writes every character.
    /// </summary>
    public static IReadOnlyList<(StyledText Piece, double Offset, double Width)> Runs(StyledText text, ILayoutResources resources, double fontSize)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(resources);

        var pieces = resources.HasFallbacks ? SplitByFace([text], resources.GetFont, resources.Fallback) : [text];
        var runs = new List<(StyledText, double, double)>(pieces.Count);
        var offset = 0d;
        foreach (var piece in pieces)
        {
            var width = resources.GetFont(piece.Style).MeasureWidth(piece.Text, fontSize);
            runs.Add((piece, offset, width));
            offset += width;
        }

        return runs;
    }

    /// <summary>
    /// Characters that are never drawn: white space, control characters, the soft hyphen and the zero-width
    /// characters. They keep the face of their text.
    /// </summary>
    public static bool IsInvisible(int codePoint) =>
        codePoint is SoftHyphen or '\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF' ||
        (Rune.IsValid(codePoint) && (Rune.IsWhiteSpace(new Rune(codePoint)) || Rune.IsControl(new Rune(codePoint))));

    private static List<List<StyledText>> SplitExplicitLines(IReadOnlyList<StyledText> spans)
    {
        var lines = new List<List<StyledText>> { new() };
        foreach (var original in spans)
        {
            var span = Normalize(original);
            var start = 0;
            for (var end = 0; end <= span.Text.Length; end++)
            {
                if (end < span.Text.Length && span.Text[end] != '\n')
                {
                    continue;
                }

                if (start > 0)
                {
                    lines.Add([]);
                }

                if (end > start)
                {
                    lines[^1].Add(span.Slice(start, end));
                }

                start = end + 1;
            }
        }

        return lines;
    }

    // Line ends as \n (\r\n and \r alike) and tabs as spaces, the segments kept in step.
    private static StyledText Normalize(StyledText span)
    {
        if (span.Text.AsSpan().IndexOfAny('\r', '\t') < 0)
        {
            return span;
        }

        if (span.Segments.Count == 0)
        {
            return span with { Text = span.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\t', ' ') };
        }

        var (text, segments) = SourceSegments.Rewrite(span.Text, span.Segments, static (text, index) => text[index] switch
        {
            '\r' when index + 1 < text.Length && text[index + 1] == '\n' => string.Empty,
            '\r' => "\n",
            '\t' => " ",
            var c => c.ToString()
        });
        return span with { Text = text, Segments = segments };
    }

    // The words of one explicit line, each with the face of the space after it; a word of soft hyphens only is no word.
    private static List<Word> SplitWords(List<StyledText> spans)
    {
        var words = new List<Word>();
        var pieces = new List<StyledText>();
        var piece = new StringBuilder();
        StyledText? pieceSpan = null;
        var pieceStart = 0;

        void EndPiece()
        {
            if (piece.Length != 0)
            {
                pieces.Add(pieceSpan!.Slice(pieceStart, pieceStart + piece.Length));
                piece.Clear();
            }
        }

        void EndWord(StyledText? gap)
        {
            EndPiece();
            if (pieces.Exists(p => p.Text.AsSpan().ContainsAnyExcept(SoftHyphen)))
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
            for (var index = 0; index < span.Text.Length; index++)
            {
                var c = span.Text[index];
                if (c == ' ')
                {
                    if (piece.Length != 0 || pieces.Count != 0)
                    {
                        EndWord(span.Slice(index, index + 1));
                    }
                    else if (words.Count != 0 && words[^1].Gap is null)
                    {
                        words[^1] = words[^1] with { Gap = span.Slice(index, index + 1) };
                    }

                    continue;
                }

                if (piece.Length == 0)
                {
                    pieceStart = index;
                }

                piece.Append(c);
            }
        }

        EndWord(null);
        return words;
    }

    // The lines, and the indexes of those that end in a word broken because it didn't fit, with the word's data path.
    private static List<List<Word>> BreakIntoLines(List<Word> words, Measure measure, double fullWidth, Dictionary<int, string?> broken, double firstLineIndent, Hyphenator? hyphenator)
    {
        var lines = new List<List<Word>>();
        var current = new List<Word>();
        var currentWidth = 0d;
        var hyphenatedLines = 0;

        foreach (var word in words)
        {
            // The last word stays whole while it can: a last line with only part of a word looks like an error.
            var isLast = ReferenceEquals(word, words[^1]);
            var rest = word;
            var automatic = false;
            while (true)
            {
                // The first line is narrower by the indent.
                var width = lines.Count == 0 ? fullWidth - firstLineIndent : fullWidth;
                var visible = rest.Visible();
                var restWidth = measure.Width(visible.Pieces);
                var leading = current.Count != 0 ? measure.GapWidth(current[^1]) : 0;
                if (currentWidth + leading + restWidth <= width + Tolerance)
                {
                    current.Add(visible);
                    currentWidth += leading + restWidth;
                    break;
                }

                if (!automatic && hyphenator is not null && (!isLast || current.Count == 0) && Hyphenate(rest, hyphenator) is { } hyphenated)
                {
                    rest = hyphenated;
                    automatic = true;
                }

                // Break at the last soft hyphen whose part plus a hyphen still fits on this line; an automatic one not
                // on too many lines in a row, unless the word has the line to itself.
                var tooMany = automatic && current.Count != 0 && hyphenatedLines >= MaximumHyphenatedLines;
                if (!tooMany && TrySplitAtSoftHyphen(rest, width - currentWidth - leading, measure) is var (head, tail))
                {
                    current.Add(head);
                    lines.Add(current);
                    current = [];
                    currentWidth = 0;
                    hyphenatedLines++;
                    rest = tail;
                    continue;
                }

                if (current.Count != 0)
                {
                    lines.Add(current);
                    current = [];
                    currentWidth = 0;
                    hyphenatedLines = 0;
                    continue;
                }

                // A word wider than the line without a usable soft hyphen: break it at the character that no longer fits.
                var pieces = BreakWord(visible, measure, width);
                var path = visible.Pieces.SelectMany(p => p.Segments).Select(segment => segment.DataPath).FirstOrDefault();
                for (var i = 0; i < pieces.Count - 1; i++)
                {
                    // One overflow per broken word: on the line where it breaks first.
                    if (i == 0)
                    {
                        broken[lines.Count] = path;
                    }

                    lines.Add([pieces[i]]);
                    hyphenatedLines = 0;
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
    /// The word with a soft hyphen at every place <paramref name="hyphenator"/> allows a break; null when there is none
    /// or part of the word is code.
    /// </summary>
    private static Word? Hyphenate(Word word, Hyphenator hyphenator)
    {
        if (word.Pieces.Any(piece => piece.Style.Code))
        {
            return null;
        }

        var points = hyphenator.BreakPoints(word.Text());
        if (points.Count == 0)
        {
            return null;
        }

        var position = 0;
        var pieces = new List<StyledText>(word.Pieces.Count);
        foreach (var piece in word.Pieces)
        {
            var start = position;
            var (text, segments) = SourceSegments.Rewrite(
                piece.Text,
                piece.Segments,
                (text, index) => points.Contains(start + index) ? $"{SoftHyphen}{text[index]}" : text[index].ToString());
            pieces.Add(piece with { Text = text, Segments = segments });
            position += piece.Text.Length;
        }

        return word with { Pieces = pieces };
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
            if (SplitAt(word, index, measure) is { } split && measure.Width(split.Head.Pieces) <= available + Tolerance)
            {
                return split;
            }
        }

        return null;
    }

    /// <summary>
    /// The word broken at its soft hyphen at <paramref name="index"/>: the visible part before it with a hyphen, and the
    /// word after it; null when a side has no text or the face has no hyphen.
    /// </summary>
    private static (Word Head, Word Tail)? SplitAt(Word word, int index, Measure measure)
    {
        var head = word.Slice(0, index).Visible();
        var tail = word.Slice(index + 1, word.Text().Length) with { Gap = word.Gap };
        if (head.Pieces.Count == 0 || tail.Visible().Pieces.Count == 0)
        {
            return null;
        }

        var last = head.Pieces[^1];
        if (!measure.Font(last.Style).CanRender('-'))
        {
            return null;
        }

        // The hyphen is added text: the segments of the piece before it stay as they are.
        return (new Word([.. head.Pieces.SkipLast(1), last with { Text = last.Text + Hyphen }], null), tail);
    }

    private static List<Word> BreakWord(Word word, Measure measure, double width)
    {
        var lines = new List<Word>();
        var pieces = new List<StyledText>();
        var piece = new StringBuilder();
        var glyphs = new List<ShapedGlyph>();
        var lineWidth = 0d;

        foreach (var span in word.Pieces)
        {
            // Between glyphs, so the characters one glyph stands for (a surrogate pair) are never split.
            glyphs.Clear();
            measure.Font(span.Style).Shape(span.Text, glyphs);
            var pieceStart = 0;
            var kerning = 0d;
            foreach (var glyph in glyphs)
            {
                var characterWidth = (glyph.Advance + kerning) * measure.FontSize;
                if ((piece.Length != 0 || pieces.Count != 0) && lineWidth + characterWidth > width + Tolerance)
                {
                    if (piece.Length != 0)
                    {
                        pieces.Add(span.Slice(pieceStart, pieceStart + piece.Length));
                        piece.Clear();
                    }

                    lines.Add(new Word([.. pieces], null));
                    pieces.Clear();
                    lineWidth = 0;
                    characterWidth = glyph.Advance * measure.FontSize;
                }

                if (piece.Length == 0)
                {
                    pieceStart = glyph.Start;
                }

                piece.Append(span.Text, glyph.Start, glyph.Length);
                lineWidth += characterWidth;
                kerning = glyph.Kerning;
            }

            if (piece.Length != 0)
            {
                pieces.Add(span.Slice(pieceStart, pieceStart + piece.Length));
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
        var pieces = new List<StyledText>(words.Count * 2);
        for (var i = 0; i < words.Count; i++)
        {
            pieces.AddRange(words[i].Pieces);
            if (i < words.Count - 1)
            {
                pieces.Add(words[i].Gap!);
            }
        }

        var runs = JoinRuns(pieces);
        var textWidth = measure.Width(runs);
        var overflow = textWidth > width + Tolerance;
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
            segments.Add(TextSegment.Of(run, offset, runWidth));
            offset += runWidth;
        }

        return new TextLine(segments)
        {
            Overflow = overflow,
            OverflowPath = overflow ? runs.SelectMany(run => run.Segments).Select(segment => segment.DataPath).FirstOrDefault() : null
        };
    }

    private static TextLine Justify(List<Word> words, Measure measure, double width)
    {
        var textWidth = 0d;
        for (var i = 0; i < words.Count; i++)
        {
            textWidth += measure.Width(words[i].Pieces) + (i < words.Count - 1 ? measure.GapWidth(words[i]) : 0);
        }

        var extra = Math.Max(0, width - textWidth) / (words.Count - 1);
        var segments = new List<TextSegment>(words.Count);
        var pieces = new List<StyledText>();
        var offset = 0d;

        for (var i = 0; i < words.Count; i++)
        {
            // The word's runs, then its space: in its last run when the face and link match, else as a run of its own.
            var isLastWord = i == words.Count - 1;
            pieces.Clear();
            pieces.AddRange(words[i].Pieces);
            if (!isLastWord)
            {
                pieces.Add(words[i].Gap!);
            }

            foreach (var run in JoinRuns(pieces))
            {
                var runWidth = measure.Width(run);
                segments.Add(TextSegment.Of(run, offset, runWidth));
                offset += runWidth;
            }

            offset += isLastWord ? 0 : extra;
        }

        return new TextLine(segments);
    }

    // Neighbouring pieces with the same face and link as one run. The text of a run is made once, not piece by piece.
    private static List<StyledText> JoinRuns(IReadOnlyList<StyledText> pieces)
    {
        var runs = new List<StyledText>();
        StringBuilder? text = null;
        var start = 0;
        for (var end = 1; end <= pieces.Count; end++)
        {
            var first = pieces[start];
            if (end < pieces.Count && pieces[end] is var piece &&
                first.Style == piece.Style && first.Link == piece.Link && first.Superscript == piece.Superscript)
            {
                continue;
            }

            if (end - start == 1)
            {
                runs.Add(first);
            }
            else
            {
                text = (text ?? new StringBuilder()).Clear();
                var hasSegments = false;
                for (var i = start; i < end; i++)
                {
                    text.Append(pieces[i].Text);
                    hasSegments |= pieces[i].Segments.Count != 0;
                }

                runs.Add(first with
                {
                    Text = text.ToString(),
                    Segments = hasSegments
                        ? SourceSegments.Concat(pieces.Skip(start).Take(end - start).Select(part => (part.Text.Length, part.Segments)))
                        : []
                });
            }

            start = end;
        }

        return runs;
    }

    /// <summary>A word: pieces in their faces, and the space after it (null at the end of an explicit line).</summary>
    private sealed record Word(IReadOnlyList<StyledText> Pieces, StyledText? Gap)
    {
        public string Text() => Pieces.Count == 1 ? Pieces[0].Text : string.Concat(Pieces.Select(piece => piece.Text));

        /// <summary>The word without soft hyphens (and without pieces that become empty).</summary>
        public Word Visible()
        {
            for (var i = 0; i < Pieces.Count; i++)
            {
                if (Pieces[i].Text.Length == 0 || Pieces[i].Text.Contains(SoftHyphen, StringComparison.Ordinal))
                {
                    return this with { Pieces = Pieces.Select(VisiblePiece).Where(p => p.Text.Length != 0).ToArray() };
                }
            }

            return this;
        }

        private static StyledText VisiblePiece(StyledText piece)
        {
            if (!piece.Text.Contains(SoftHyphen, StringComparison.Ordinal))
            {
                return piece;
            }

            var (text, segments) = SourceSegments.Rewrite(
                piece.Text,
                piece.Segments,
                static (text, index) => text[index] == SoftHyphen ? string.Empty : text[index].ToString());
            return piece with { Text = text, Segments = segments };
        }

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
                    pieces.Add(piece.Slice(from - position, to - position));
                }

                position += piece.Text.Length;
            }

            return new Word(pieces, null);
        }
    }

    private sealed class Measure(Func<FontStyle, IFontMetrics> fonts, double fontSize)
    {
        // Most text is in one face, so the last one is at hand; the others wait in a dictionary.
        private Dictionary<FontStyle, IFontMetrics>? _fonts;
        private FontStyle? _lastStyle;
        private IFontMetrics? _lastFont;

        public double FontSize { get; } = fontSize;

        public IFontMetrics Font(FontStyle style)
        {
            if (_lastFont is not null && style == _lastStyle)
            {
                return _lastFont;
            }

            IFontMetrics? font = null;
            if (_fonts?.TryGetValue(style, out font) != true)
            {
                font = fonts(style);
                if (_lastFont is not null)
                {
                    _fonts ??= new() { [_lastStyle!.Value] = _lastFont };
                    _fonts[style] = font;
                }
            }

            _lastStyle = style;
            _lastFont = font;
            return font!;
        }

        public double Width(StyledText piece)
        {
            try
            {
                return Font(piece.Style).MeasureWidth(piece.Text, piece.Superscript ? FontSize * Superscript(piece.Text).Scale : FontSize);
            }
            catch (MissingGlyphException ex) when (ex.DataPath is null)
            {
                ex.DataPath = SourceSegments.PathAt(piece.Segments, piece.Text.IndexOf(char.ConvertFromUtf32(ex.CodePoint), StringComparison.Ordinal));
                throw;
            }
        }

        /// <summary>The width of pieces next to each other, measured as they are written: those in one face as one run.</summary>
        public double Width(IReadOnlyList<StyledText> pieces)
        {
            if (pieces.Count < 2)
            {
                return pieces.Count == 0 ? 0 : Width(pieces[0]);
            }

            return JoinRuns(pieces).Sum(Width);
        }

        public double GapWidth(Word word) => word.Gap is { } gap ? Width(gap) : 0;
    }
}
