using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>A piece of a line written as one text run; <see cref="Offset"/> is relative to the line's left edge.</summary>
internal sealed record TextSegment(string Text, double Offset, double Width);

/// <summary>One line of laid-out text; an empty line (from an explicit blank line) has no segments.</summary>
internal sealed record TextLine(IReadOnlyList<TextSegment> Segments);

/// <summary>
/// Breaks text into lines: explicit line breaks first, then greedy breaking at spaces; a word that doesn't fit breaks
/// at its last soft hyphen (U+00AD) where the part before it plus a hyphen still fits, and a word wider than the line
/// that has no such soft hyphen breaks at the character that no longer fits. Soft hyphens are invisible and take no
/// width; at a line break the line ends with <c>-</c> instead (only when the font has a hyphen). Each line is one
/// segment including its spaces, except justified lines, which are written word by word (each word followed by its
/// space) with the extra space distributed between the words. The last line of a paragraph (and of each explicit
/// line) stays left-aligned when justified.
/// </summary>
internal static class TextLayouter
{
    private const double Tolerance = 1e-6;
    private const char SoftHyphen = '\u00AD';
    private const string Hyphen = "-";

    public static IReadOnlyList<TextLine> Layout(
        string text,
        IFontMetrics font,
        double fontSize,
        double width,
        TextAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);

        var lines = new List<TextLine>();
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\t', ' ');

        foreach (var paragraphLine in normalized.Split('\n'))
        {
            // Words keep their soft hyphens until they are placed; a word of soft hyphens only is no word.
            var words = paragraphLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(word => Visible(word).Length != 0)
                .ToArray();
            if (words.Length == 0)
            {
                lines.Add(new TextLine([]));
                continue;
            }

            var brokenLines = BreakIntoLines(words, font, fontSize, width);
            for (var i = 0; i < brokenLines.Count; i++)
            {
                var isLast = i == brokenLines.Count - 1;
                lines.Add(Align(brokenLines[i], font, fontSize, width, alignment, isLast));
            }
        }

        return lines;
    }

    private static List<List<string>> BreakIntoLines(string[] words, IFontMetrics font, double fontSize, double width)
    {
        var lines = new List<List<string>>();
        var current = new List<string>();
        var currentWidth = 0d;
        var spaceWidth = font.MeasureWidth(" ", fontSize);
        double? hyphenWidth = font.CanRender('-') ? font.MeasureWidth(Hyphen, fontSize) : null;

        foreach (var word in words)
        {
            var rest = word;
            while (true)
            {
                var visible = Visible(rest);
                var restWidth = font.MeasureWidth(visible, fontSize);
                var leading = current.Count != 0 ? spaceWidth : 0;
                if (currentWidth + leading + restWidth <= width + Tolerance)
                {
                    current.Add(visible);
                    currentWidth += leading + restWidth;
                    break;
                }

                // Break at the last soft hyphen whose part plus a hyphen still fits on this line.
                if (hyphenWidth is { } hyphen &&
                    TrySplitAtSoftHyphen(rest, width - currentWidth - leading - hyphen, font, fontSize) is var (head, tail))
                {
                    current.Add(head + Hyphen);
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
                var pieces = BreakWord(visible, font, fontSize, width);
                for (var i = 0; i < pieces.Count - 1; i++)
                {
                    lines.Add([pieces[i]]);
                }

                current.Add(pieces[^1]);
                currentWidth = font.MeasureWidth(pieces[^1], fontSize);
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
    /// The visible text before the last soft hyphen of <paramref name="word"/> that fits in <paramref name="available"/>
    /// points, and the word after it (soft hyphens kept); null when no soft hyphen with text on both sides fits.
    /// </summary>
    private static (string Head, string Tail)? TrySplitAtSoftHyphen(string word, double available, IFontMetrics font, double fontSize)
    {
        for (var index = word.LastIndexOf(SoftHyphen); index > 0; index = word.LastIndexOf(SoftHyphen, index - 1))
        {
            var head = Visible(word[..index]);
            var tail = word[(index + 1)..];
            if (head.Length != 0 && Visible(tail).Length != 0 && font.MeasureWidth(head, fontSize) <= available + Tolerance)
            {
                return (head, tail);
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

    private static List<string> BreakWord(string word, IFontMetrics font, double fontSize, double width)
    {
        var pieces = new List<string>();
        var piece = new StringBuilder();
        var pieceWidth = 0d;

        // By code point, so a character outside the BMP (a surrogate pair) is never split.
        var rest = word.AsSpan();
        while (!rest.IsEmpty)
        {
            Rune.DecodeFromUtf16(rest, out var rune, out var length);
            var characterWidth = font.GetAdvanceWidth(rune.Value) * fontSize;
            if (piece.Length != 0 && pieceWidth + characterWidth > width + Tolerance)
            {
                pieces.Add(piece.ToString());
                piece.Clear();
                pieceWidth = 0;
            }

            piece.Append(rest[..length]);
            rest = rest[length..];
            pieceWidth += characterWidth;
        }

        pieces.Add(piece.ToString());
        return pieces;
    }

    private static TextLine Align(
        List<string> words,
        IFontMetrics font,
        double fontSize,
        double width,
        TextAlignment alignment,
        bool isLastLine)
    {
        var text = string.Join(' ', words);
        var textWidth = font.MeasureWidth(text, fontSize);
        var free = Math.Max(0, width - textWidth);

        switch (alignment)
        {
            case TextAlignment.Center:
                return new TextLine([new TextSegment(text, free / 2, textWidth)]);
            case TextAlignment.Right:
                return new TextLine([new TextSegment(text, free, textWidth)]);
            case TextAlignment.Justify when !isLastLine && words.Count > 1:
                return Justify(words, font, fontSize, free);
            default:
                return new TextLine([new TextSegment(text, 0, textWidth)]);
        }
    }

    private static TextLine Justify(List<string> words, IFontMetrics font, double fontSize, double free)
    {
        var extra = free / (words.Count - 1);
        var spaceWidth = font.MeasureWidth(" ", fontSize);
        var segments = new List<TextSegment>(words.Count);
        var offset = 0d;

        for (var i = 0; i < words.Count; i++)
        {
            var wordWidth = font.MeasureWidth(words[i], fontSize);
            var isLastWord = i == words.Count - 1;
            var segmentText = isLastWord ? words[i] : words[i] + " ";
            var segmentWidth = isLastWord ? wordWidth : wordWidth + spaceWidth;

            segments.Add(new TextSegment(segmentText, offset, segmentWidth));
            offset += wordWidth + spaceWidth + extra;
        }

        return new TextLine(segments);
    }
}
