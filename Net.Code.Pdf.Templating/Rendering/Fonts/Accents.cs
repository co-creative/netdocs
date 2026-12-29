using System.Buffers;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// Finds characters written in parts: a letter followed by its accents (<c>e</c> and U+0301), as macOS writes file names, a
/// kana with its voicing mark, or the parts of a Hangul syllable. Fonts have a glyph for the whole character (<c>é</c>), and
/// seldom place the parts.
/// </summary>
internal static class Accents
{
    // What can follow a character and become one with it in Unicode's normalization form C, for the scripts the layout can set.
    private static readonly SearchValues<char> Parts = SearchValues.Create(
        [.. Range('\u0300', '\u036F'), .. Range('\u1161', '\u1175'), .. Range('\u11A8', '\u11C2'), '\u3099', '\u309A']);

    /// <summary>Whether <paramref name="text"/> may have a character written in parts; false for nearly every text.</summary>
    public static bool MayHaveParts(ReadOnlySpan<char> text) => text.ContainsAny(Parts);

    /// <summary>
    /// The next character written in parts from <paramref name="start"/> on: where it starts and ends, and the same character
    /// composed. False when there is none.
    /// </summary>
    public static bool TryFind(string text, int start, out (int Start, int End, string Composed) found)
    {
        var position = start;
        while (position < text.Length && text.AsSpan(position).IndexOfAny(Parts) is var next and >= 0)
        {
            var first = position + next - 1;
            var end = position + next + 1;
            while (end < text.Length && Parts.Contains(text[end]))
            {
                end++;
            }

            // Nothing outside the BMP is composed from these parts, and half a surrogate pair can't be normalized.
            if (first >= start && !char.IsSurrogate(text[first]))
            {
                var parts = text[first..end];
                var composed = parts.Normalize(NormalizationForm.FormC);
                if (!composed.Equals(parts, StringComparison.Ordinal))
                {
                    found = (first, end, composed);
                    return true;
                }
            }

            position = end;
        }

        found = default;
        return false;
    }

    private static IEnumerable<char> Range(char first, char last) => Enumerable.Range(first, last - first + 1).Select(value => (char)value);
}
