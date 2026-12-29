using System.Runtime.InteropServices;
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
        if (start == 0 && end == Text.Length)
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
    public static (double Scale, double Rise) Superscript(ReadOnlySpan<char> text) => text.ContainsAnyExcept('*') ? (0.65, 0.35) : (1, 0);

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
    /// A caller that lays out many texts gives the <paramref name="workspace"/>, so its lists are made once.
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
        bool evenSpacing = false,
        Workspace? workspace = null)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(fonts);

        spans = Compose(spans, fonts, fallback);
        if (fallback is not null)
        {
            spans = SplitByFace(spans, fonts, fallback);
        }

        workspace ??= new Workspace();
        var measure = workspace.MeasureWith(fonts, fontSize);
        var lines = workspace.Lines;
        lines.Clear();
        var indent = Math.Clamp(firstLineIndent, 0, width / 2);
        var words = workspace.Words;
        SplitExplicitLines(spans, workspace);
        for (var explicitLine = 0; explicitLine < workspace.SpanEnds.Count; explicitLine++)
        {
            var first = lines.Count == 0 && indent > 0;
            words.Clear();
            var start = explicitLine == 0 ? 0 : workspace.SpanEnds[explicitLine - 1];
            SplitWords(CollectionsMarshal.AsSpan(workspace.Spans)[start..workspace.SpanEnds[explicitLine]], words);
            if (words.Count == 0)
            {
                lines.Add(new TextLine([]));
                continue;
            }

            var broken = (evenSpacing && alignment == TextAlignment.Justify ? BreakEvenly(words, measure, width, first ? indent : 0, hyphenator) : null) ??
                BreakIntoLines(words, measure, width, first ? indent : 0, hyphenator);
            for (var i = 0; i < broken.Count; i++)
            {
                var isLast = i == broken.Count - 1;
                var shift = first && i == 0 ? indent : 0;
                var line = Align(broken[i], measure, width - shift, alignment, isLast);
                if (shift > 0)
                {
                    line = line with { Segments = line.Segments.Select(segment => segment with { Offset = segment.Offset + shift }).ToArray() };
                }

                if (broken.Overflows?.TryGetValue(i, out var path) == true)
                {
                    line = line with { Overflow = true, OverflowPath = path };
                }

                lines.Add(line);
            }
        }

        TextLine[] result = [.. lines];
        lines.Clear();
        return result;
    }

    /// <summary>
    /// The spans with every character that is written in parts (<c>e</c> and an accent) as one character, where its face has
    /// a glyph for that. A face that has only the parts keeps them; when it has neither, a fallback font may have the character.
    /// </summary>
    public static IReadOnlyList<StyledText> Compose(
        IReadOnlyList<StyledText> spans,
        Func<FontStyle, IFontMetrics> fonts,
        Func<FontStyle, int, FontStyle?>? fallback)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(fonts);

        StyledText[]? result = null;
        for (var i = 0; i < spans.Count; i++)
        {
            if (Accents.MayHaveParts(spans[i].Text))
            {
                result ??= [.. spans];
                result[i] = Compose(spans[i], fonts(spans[i].Style), fallback);
            }
        }

        return result ?? spans;
    }

    private static StyledText Compose(StyledText span, IFontMetrics font, Func<FontStyle, int, FontStyle?>? fallback)
    {
        var text = new StringBuilder(span.Text.Length);
        var segments = new List<(int Length, IReadOnlyList<SourceSegment> Segments)>();
        var copied = 0;
        var position = 0;
        while (Accents.TryFind(span.Text, position, out var found))
        {
            position = found.End;
            if (!CanRenderAll(found.Composed) &&
                (fallback is null || CanRenderAll(span.Text[found.Start..found.End]) || !FallbackRenders(found.Composed)))
            {
                continue;
            }

            Copy(copied, found.Start);
            text.Append(found.Composed);

            // The composed character is never longer than its parts, and comes from where the letter comes from.
            segments.Add((found.Composed.Length, SourceSegments.Slice(span.Segments, found.Start, found.Start + found.Composed.Length)));
            copied = found.End;
        }

        if (copied == 0)
        {
            return span;
        }

        Copy(copied, span.Text.Length);
        return span with { Text = text.ToString(), Segments = SourceSegments.Concat(segments) };

        void Copy(int start, int end)
        {
            text.Append(span.Text, start, end - start);
            segments.Add((end - start, SourceSegments.Slice(span.Segments, start, end)));
        }

        bool CanRenderAll(string characters)
        {
            foreach (var rune in characters.EnumerateRunes())
            {
                if (!font.CanRender(rune.Value))
                {
                    return false;
                }
            }

            return true;
        }

        bool FallbackRenders(string characters)
        {
            foreach (var rune in characters.EnumerateRunes())
            {
                if (!font.CanRender(rune.Value) && fallback(span.Style, rune.Value) is null)
                {
                    return false;
                }
            }

            return true;
        }
    }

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

        var composed = Compose([text], resources.GetFont, resources.HasFallbacks ? resources.Fallback : null);
        var pieces = resources.HasFallbacks ? SplitByFace(composed, resources.GetFont, resources.Fallback) : composed;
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

    // The spans of every explicit line (split at '\n'), tabs as spaces.
    private static void SplitExplicitLines(IReadOnlyList<StyledText> spans, Workspace workspace)
    {
        workspace.Spans.Clear();
        workspace.SpanEnds.Clear();
        for (var i = 0; i < spans.Count; i++)
        {
            var span = Normalize(spans[i]);
            var start = 0;
            while (true)
            {
                var length = span.Text.AsSpan(start).IndexOf('\n');
                var end = length < 0 ? span.Text.Length : start + length;
                if (end > start)
                {
                    workspace.Spans.Add(new TextRange(span, start, end));
                }

                if (length < 0)
                {
                    break;
                }

                workspace.SpanEnds.Add(workspace.Spans.Count);
                start = end + 1;
            }
        }

        workspace.SpanEnds.Add(workspace.Spans.Count);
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
    private static void SplitWords(ReadOnlySpan<TextRange> spans, List<Word> words)
    {
        var word = default(Word);
        foreach (var span in spans)
        {
            var text = span.Text;
            var index = 0;
            while (index < text.Length)
            {
                if (text[index] == ' ')
                {
                    EndWord(words, word, span.Slice(index, index + 1));
                    word = default;
                    index++;
                    continue;
                }

                var length = text[index..].IndexOf(' ');
                var end = length < 0 ? text.Length : index + length;
                word = word.Add(span.Slice(index, end));
                index = end;
            }
        }

        EndWord(words, word, default);
    }

    // The first space after a word is its gap; more spaces are dropped.
    private static void EndWord(List<Word> words, Word word, TextRange gap)
    {
        if (word.HasText())
        {
            words.Add(word with { Gap = gap });
        }
        else if (!gap.IsEmpty && words.Count != 0 && words[^1].Gap.IsEmpty)
        {
            words[^1] = words[^1] with { Gap = gap };
        }
    }

    private static BrokenLines BreakIntoLines(List<Word> words, Measure measure, double fullWidth, double firstLineIndent, Hyphenator? hyphenator)
    {
        var lines = measure.Workspace.Broken;
        lines.Clear();
        var currentWidth = 0d;
        var hyphenatedLines = 0;

        for (var index = 0; index < words.Count; index++)
        {
            // The last word stays whole while it can: a last line with only part of a word looks like an error.
            var isLast = index == words.Count - 1;
            var rest = words[index];
            var automatic = false;
            while (true)
            {
                // The first line is narrower by the indent.
                var width = lines.Count == 0 ? fullWidth - firstLineIndent : fullWidth;
                var visible = rest.Visible();
                var restWidth = measure.Width(visible);
                var leading = lines.CurrentCount != 0 ? measure.GapWidth(lines.Last) : 0;
                if (currentWidth + leading + restWidth <= width + Tolerance)
                {
                    lines.Add(visible);
                    currentWidth += leading + restWidth;
                    break;
                }

                if (!automatic && hyphenator is not null && (!isLast || lines.CurrentCount == 0) && Hyphenate(rest, hyphenator) is { } hyphenated)
                {
                    rest = hyphenated;
                    automatic = true;
                }

                // Break at the last soft hyphen whose part plus a hyphen still fits on this line; an automatic one not
                // on too many lines in a row, unless the word has the line to itself.
                var tooMany = automatic && lines.CurrentCount != 0 && hyphenatedLines >= MaximumHyphenatedLines;
                if (!tooMany && TrySplitAtSoftHyphen(rest, width - currentWidth - leading, measure) is var (head, tail))
                {
                    lines.Add(head);
                    lines.EndLine();
                    currentWidth = 0;
                    hyphenatedLines++;
                    rest = tail;
                    continue;
                }

                if (lines.CurrentCount != 0)
                {
                    lines.EndLine();
                    currentWidth = 0;
                    hyphenatedLines = 0;
                    continue;
                }

                // A word wider than the line without a usable soft hyphen: break it at the character that no longer fits.
                var pieces = BreakWord(visible, measure, width);
                var path = visible.FirstDataPath();
                for (var i = 0; i < pieces.Count - 1; i++)
                {
                    // One overflow per broken word: on the line where it breaks first.
                    if (i == 0)
                    {
                        (lines.Overflows ??= [])[lines.Count] = path;
                    }

                    lines.Add(pieces[i]);
                    lines.EndLine();
                    hyphenatedLines = 0;
                }

                lines.Add(pieces[^1]);
                currentWidth = measure.Width(pieces[^1]);
                break;
            }
        }

        if (lines.CurrentCount != 0)
        {
            lines.EndLine();
        }

        return lines;
    }

    /// <summary>
    /// The word with a soft hyphen at every place <paramref name="hyphenator"/> allows a break; null when there is none
    /// or part of the word is code.
    /// </summary>
    private static Word? Hyphenate(Word word, Hyphenator hyphenator)
    {
        for (var i = 0; i < word.Count; i++)
        {
            if (word[i].Style.Code)
            {
                return null;
            }
        }

        var points = hyphenator.BreakPoints(word.Text());
        if (points.Count == 0)
        {
            return null;
        }

        var position = 0;
        var result = new Word { Gap = word.Gap };
        for (var i = 0; i < word.Count; i++)
        {
            var piece = word[i].ToStyledText();
            var start = position;
            var (text, segments) = SourceSegments.Rewrite(
                piece.Text,
                piece.Segments,
                (text, index) => points.Contains(start + index) ? $"{SoftHyphen}{text[index]}" : text[index].ToString());
            result = result.Add(TextRange.Of(piece with { Text = text, Segments = segments }));
            position += piece.Text.Length;
        }

        return result;
    }

    /// <summary>
    /// The visible part before the last soft hyphen of <paramref name="word"/> that fits in <paramref name="available"/>
    /// points with a hyphen added (in the face of the text before it), and the word after it (soft hyphens kept); null
    /// when no soft hyphen with text on both sides fits.
    /// </summary>
    private static (Word Head, Word Tail)? TrySplitAtSoftHyphen(Word word, double available, Measure measure)
    {
        if (!word.HasSoftHyphen())
        {
            return null;
        }

        var raw = word.Text();
        for (var index = raw.LastIndexOf(SoftHyphen); index > 0; index = raw.LastIndexOf(SoftHyphen, index - 1))
        {
            if (SplitAt(word, index, measure) is { } split && measure.Width(split.Head) <= available + Tolerance)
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
        var tail = word.Slice(index + 1, word.Length) with { Gap = word.Gap };
        if (head.Count == 0 || tail.Visible().Count == 0)
        {
            return null;
        }

        var last = head[head.Count - 1];
        if (!measure.Font(last.Style).CanRender('-'))
        {
            return null;
        }

        // The hyphen is added text: the segments of the piece before it stay as they are.
        var text = last.ToStyledText();
        return (head.WithLast(TextRange.Of(text with { Text = text.Text + Hyphen })), tail);
    }

    private static List<Word> BreakWord(Word word, Measure measure, double width)
    {
        var lines = new List<Word>();
        var line = default(Word);
        var glyphs = new List<ShapedGlyph>();
        var lineWidth = 0d;

        for (var i = 0; i < word.Count; i++)
        {
            // Between glyphs, so the characters one glyph stands for (a surrogate pair) are never split.
            var piece = word[i];
            glyphs.Clear();
            measure.Font(piece.Style).Shape(piece.Text, glyphs);
            var start = 0;
            var end = 0;
            var kerning = 0d;
            foreach (var glyph in glyphs)
            {
                var characterWidth = (glyph.Advance + kerning) * measure.FontSize;
                if ((end > start || line.Count != 0) && lineWidth + characterWidth > width + Tolerance)
                {
                    lines.Add(end > start ? line.Add(piece.Slice(start, end)) : line);
                    line = default;
                    start = glyph.Start;
                    lineWidth = 0;
                    characterWidth = glyph.Advance * measure.FontSize;
                }

                end = glyph.Start + glyph.Length;
                lineWidth += characterWidth;
                kerning = glyph.Kerning;
            }

            if (end > start)
            {
                line = line.Add(piece.Slice(start, end));
            }
        }

        lines.Add(line with { Gap = word.Gap });
        return lines;
    }

    private static TextLine Align(ReadOnlySpan<Word> words, Measure measure, double width, TextAlignment alignment, bool isLastLine)
    {
        if (alignment == TextAlignment.Justify && !isLastLine && words.Length > 1)
        {
            return Justify(words, measure, width);
        }

        // One segment per run of the same face and link, spaces included.
        measure.Runs.Clear();
        for (var i = 0; i < words.Length; i++)
        {
            measure.Runs.Add(words[i]);
            if (i < words.Length - 1)
            {
                measure.Runs.Add(words[i].Gap);
            }
        }

        var runs = measure.Runs.Join();
        var textWidth = 0d;
        for (var i = 0; i < runs.Count; i++)
        {
            textWidth += measure.Width(runs[i]);
        }

        var overflow = textWidth > width + Tolerance;
        var free = Math.Max(0, width - textWidth);
        var offset = alignment switch
        {
            TextAlignment.Center => free / 2,
            TextAlignment.Right => free,
            _ => 0
        };

        var segments = new TextSegment[runs.Count];
        for (var i = 0; i < segments.Length; i++)
        {
            var runWidth = segments.Length == 1 ? textWidth : measure.Width(runs[i]);
            segments[i] = TextSegment.Of(runs[i].ToStyledText(), offset, runWidth);
            offset += runWidth;
        }

        return new TextLine(segments)
        {
            Overflow = overflow,
            OverflowPath = overflow ? segments.SelectMany(segment => segment.Sources).Select(source => source.DataPath).FirstOrDefault() : null
        };
    }

    private static TextLine Justify(ReadOnlySpan<Word> words, Measure measure, double width)
    {
        var textWidth = 0d;
        for (var i = 0; i < words.Length; i++)
        {
            textWidth += measure.Width(words[i]) + (i < words.Length - 1 ? measure.GapWidth(words[i]) : 0);
        }

        var extra = Math.Max(0, width - textWidth) / (words.Length - 1);
        var segments = new List<TextSegment>(words.Length);
        var offset = 0d;

        for (var i = 0; i < words.Length; i++)
        {
            // The word's runs, then its space: in its last run when the face and link match, else as a run of its own.
            var isLastWord = i == words.Length - 1;
            measure.Runs.Clear();
            measure.Runs.Add(words[i]);
            if (!isLastWord)
            {
                measure.Runs.Add(words[i].Gap);
            }

            var runs = measure.Runs.Join();
            for (var run = 0; run < runs.Count; run++)
            {
                var runWidth = measure.Width(runs[run]);
                segments.Add(TextSegment.Of(runs[run].ToStyledText(), offset, runWidth));
                offset += runWidth;
            }

            offset += isLastWord ? 0 : extra;
        }

        return new TextLine(segments);
    }

    internal sealed class Measure(Func<FontStyle, IFontMetrics> fonts, double fontSize, Workspace workspace)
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

        public Workspace Workspace => workspace;

        public bool IsFor(Func<FontStyle, IFontMetrics> otherFonts, double size) => ReferenceEquals(otherFonts, fonts) && size.Equals(FontSize);

        /// <summary>For the runs of the line being aligned.</summary>
        public RunJoiner Runs => workspace.Runs;

        public double Width(TextRange piece)
        {
            try
            {
                return Font(piece.Style).MeasureWidth(piece.Text, piece.Source.Superscript ? FontSize * Superscript(piece.Text).Scale : FontSize);
            }
            catch (MissingGlyphException ex) when (ex.DataPath is null)
            {
                var text = piece.ToStyledText();
                ex.DataPath = SourceSegments.PathAt(text.Segments, text.Text.IndexOf(char.ConvertFromUtf32(ex.CodePoint), StringComparison.Ordinal));
                throw;
            }
        }

        /// <summary>The width of a word, measured as it is written: its pieces in one face as one run.</summary>
        public double Width(Word word)
        {
            if (word.Count < 2)
            {
                return word.Count == 0 ? 0 : Width(word[0]);
            }

            var joiner = workspace.WordRuns;
            joiner.Clear();
            joiner.Add(word);
            var width = 0d;
            var runs = joiner.Join();
            for (var i = 0; i < runs.Count; i++)
            {
                width += Width(runs[i]);
            }

            return width;
        }

        public double GapWidth(Word word) => word.Gap.IsEmpty ? 0 : Width(word.Gap);
    }
}
