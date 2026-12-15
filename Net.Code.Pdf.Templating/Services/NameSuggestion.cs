namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Finds the known name an unknown one probably meant: a candidate equal ignoring case, else the single closest
/// candidate at most two edits away (Damerau-Levenshtein, ignoring case; a tie suggests none). A name is never
/// suggested for one shorter than the edits it takes.
/// </summary>
internal static class NameSuggestion
{
    private const int MaxDistance = 2;

    /// <summary>The candidate <paramref name="name"/> probably meant, or <see langword="null"/>.</summary>
    public static string? Find(string name, IEnumerable<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(candidates);

        var distinct = candidates.Where(candidate => !string.IsNullOrEmpty(candidate)).Distinct(StringComparer.Ordinal).ToList();
        if (name.Length == 0 || distinct.Contains(name, StringComparer.Ordinal))
        {
            return null;
        }

        var sameLetters = distinct.Where(candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (sameLetters.Count != 0)
        {
            return sameLetters.Count == 1 ? sameLetters[0] : null;
        }

        string? best = null;
        var bestDistance = int.MaxValue;
        var tie = false;
        foreach (var candidate in distinct)
        {
            var distance = Distance(name.ToLowerInvariant(), candidate.ToLowerInvariant());
            if (distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
                tie = false;
            }
            else if (distance == bestDistance)
            {
                tie = true;
            }
        }

        return best is not null && !tie && bestDistance <= MaxDistance && bestDistance < name.Length ? best : null;
    }

    /// <summary><c> Did you mean 'x'?</c> for the candidate <see cref="Find"/> returns, or an empty string.</summary>
    public static string DidYouMean(string name, IEnumerable<string> candidates) =>
        Find(name, candidates) is { } suggestion ? $" Did you mean '{suggestion}'?" : string.Empty;

    /// <summary>
    /// The optimal string alignment distance: insertions, deletions, substitutions and transpositions of two adjacent
    /// characters each count as one edit.
    /// </summary>
    internal static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }

        return d[a.Length, b.Length];
    }
}
