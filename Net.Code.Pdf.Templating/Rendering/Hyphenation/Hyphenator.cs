using System.Reflection;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Hyphenation;

/// <summary>
/// Where words of one language may break: TeX's (Liang's) hyphenation patterns. A digit in a pattern stands between two
/// letters; the highest digit of all patterns that match a word wins at each place, and an odd one allows a break.
/// Immutable, so documents share it.
/// </summary>
internal sealed class Hyphenator
{
    /// <summary>The fewest letters before a break.</summary>
    public const int MinimumBefore = 2;

    /// <summary>The fewest letters after a break.</summary>
    public const int MinimumAfter = 3;

    private readonly Dictionary<string, byte[]> _patterns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int[]> _exceptions = new(StringComparer.Ordinal);
    private readonly int _longest;

    /// <summary>Reads patterns: one per line, exceptions as <c>=ta-ble</c>, comments from <c>%</c>.</summary>
    public Hyphenator(TextReader patterns)
    {
        ArgumentNullException.ThrowIfNull(patterns);

        while (patterns.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '%')
            {
                continue;
            }

            if (line[0] == '=')
            {
                var parts = line[1..].Split('-');
                var breaks = new int[parts.Length - 1];
                for (var i = 0; i < breaks.Length; i++)
                {
                    breaks[i] = (i == 0 ? 0 : breaks[i - 1]) + parts[i].Length;
                }

                _exceptions[string.Concat(parts)] = breaks;
                continue;
            }

            var letters = new StringBuilder(line.Length);
            var values = new byte[line.Length + 1];
            foreach (var c in line)
            {
                if (char.IsAsciiDigit(c))
                {
                    values[letters.Length] = (byte)(c - '0');
                }
                else
                {
                    letters.Append(c);
                }
            }

            _patterns[letters.ToString()] = values[..(letters.Length + 1)];
            _longest = Math.Max(_longest, letters.Length);
        }
    }

    /// <summary>Reads the embedded patterns <paramref name="name"/> (<c>nl</c>, <c>de-1996</c>).</summary>
    public static Hyphenator Load(string name)
    {
        var resource = $"Net.Code.Pdf.Templating.Hyphenation.{name}.txt";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The embedded resource '{resource}' is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return new Hyphenator(reader);
    }

    /// <summary>
    /// The places, in order, where <paramref name="text"/> (the characters between two spaces) may break: before the
    /// character at each index. Only text whose first to last letter are letters, apostrophes and hyphens has any:
    /// numbers, addresses, paths and text with a soft hyphen stay whole. Each run of letters is a word of its own;
    /// one with a capital after its first letter (<c>BTW</c>, <c>JavaScript</c>) stays whole.
    /// </summary>
    public IReadOnlyList<int> BreakPoints(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var first = 0;
        var end = text.Length;
        while (first < end && !char.IsLetter(text[first]))
        {
            first++;
        }

        while (end > first && !char.IsLetter(text[end - 1]))
        {
            end--;
        }

        if (end - first < MinimumBefore + MinimumAfter || text.Contains('\u00AD', StringComparison.Ordinal))
        {
            return [];
        }

        for (var i = first; i < end; i++)
        {
            if (!char.IsLetter(text[i]) && !IsJoiner(text[i]))
            {
                return [];
            }
        }

        var points = new List<int>();
        for (var start = first; start < end; start++)
        {
            var stop = start;
            while (stop < end && char.IsLetter(text[stop]))
            {
                stop++;
            }

            AddBreakPoints(text.AsSpan(start, stop - start), start, points);
            start = stop;
        }

        return points;
    }

    // An apostrophe, a hyphen or a dash: ends a word inside a text without spaces.
    private static bool IsJoiner(char c) => c is '\'' or '\u2019' or '-' or '\u2010' or '\u2011' or '\u2013' or '\u2014';

    private void AddBreakPoints(ReadOnlySpan<char> word, int offset, List<int> points)
    {
        if (word.Length < MinimumBefore + MinimumAfter || HasInnerCapital(word))
        {
            return;
        }

        // The word between two dots, which stand for its start and end in the patterns.
        var dotted = new char[word.Length + 2];
        dotted[0] = '.';
        dotted[^1] = '.';
        for (var i = 0; i < word.Length; i++)
        {
            dotted[i + 1] = char.ToLowerInvariant(word[i]);
        }

        if (_exceptions.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(dotted.AsSpan(1, word.Length), out var breaks))
        {
            points.AddRange(breaks.Where(index => index >= MinimumBefore && index <= dotted.Length - 2 - MinimumAfter).Select(index => offset + index));
            return;
        }

        var values = new byte[dotted.Length + 1];
        var lookup = _patterns.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var start = 0; start < dotted.Length; start++)
        {
            for (var length = 1; length <= _longest && start + length <= dotted.Length; length++)
            {
                if (lookup.TryGetValue(dotted.AsSpan(start, length), out var pattern))
                {
                    for (var i = 0; i < pattern.Length; i++)
                    {
                        values[start + i] = Math.Max(values[start + i], pattern[i]);
                    }
                }
            }
        }

        for (var index = MinimumBefore; index <= word.Length - MinimumAfter; index++)
        {
            if (values[index + 1] % 2 == 1)
            {
                points.Add(offset + index);
            }
        }
    }

    // A capital after the first letter; the Dutch IJ (IJsland) counts as one letter.
    private static bool HasInnerCapital(ReadOnlySpan<char> word)
    {
        for (var i = word.StartsWith("IJ", StringComparison.Ordinal) ? 2 : 1; i < word.Length; i++)
        {
            if (char.IsUpper(word[i]))
            {
                return true;
            }
        }

        return false;
    }
}
