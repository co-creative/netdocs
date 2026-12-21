using System.Globalization;
using Net.Code.Pdf.Models;

namespace Net.Code.Pdf.Parsing;

internal static class PageRangeParser
{
    public static IReadOnlyList<PageRange> Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("Ranges cannot be empty.", nameof(text));
        }

        var ranges = new List<PageRange>();
        var rawTokens = text.Split(',');

        foreach (var rawToken in rawTokens)
        {
            var token = rawToken.Trim();
            if (token.Length == 0)
            {
                throw new ArgumentException("Ranges contain an empty token.", nameof(text));
            }

            ranges.Add(ParseToken(token));
        }

        EnsureNoOverlap(ranges);

        return ranges;
    }

    private static PageRange ParseToken(string token)
    {
        if (token.Contains('-', StringComparison.Ordinal))
        {
            var parts = token.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
            {
                throw new ArgumentException($"Invalid range token '{token}'. Use page, start-end, -end, start-, or -.");
            }

            var hasStart = parts[0].Length > 0;
            var hasEnd = parts[1].Length > 0;

            var start = hasStart ? ParsePositivePage(parts[0], token) : 1;
            var end = hasEnd ? ParsePositivePage(parts[1], token) : int.MaxValue;

            if (start > end)
            {
                throw new ArgumentException($"Invalid range token '{token}'. Start page must be less than or equal to end page.");
            }

            return new PageRange(start, end);
        }

        var page = ParsePositivePage(token, token);
        return new PageRange(page, page);
    }

    private static int ParsePositivePage(string value, string token)
    {
        // Digits only: no sign, separators or whitespace (tokens are trimmed), the same on every culture.
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var page))
        {
            throw new ArgumentException($"Invalid range token '{token}'. '{value}' is not a valid page number.");
        }

        if (page <= 0)
        {
            throw new ArgumentException($"Invalid range token '{token}'. Page numbers must be greater than zero.");
        }

        return page;
    }

    private static void EnsureNoOverlap(IReadOnlyList<PageRange> ranges)
    {
        var ordered = ranges
            .OrderBy(range => range.Start)
            .ThenBy(range => range.End)
            .ToArray();

        for (var i = 1; i < ordered.Length; i++)
        {
            if (ordered[i].Start <= ordered[i - 1].End)
            {
                throw new ArgumentException(
                    $"Ranges overlap or duplicate pages: '{ordered[i - 1]}' and '{ordered[i]}'.");
            }
        }
    }
}
