namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Finds the known name an unknown one probably meant: a candidate equal ignoring case, else the single closest
/// candidate at most two edits away (Damerau-Levenshtein, ignoring case; a tie suggests none).
/// </summary>
internal static class NameSuggestion
{
    private const int MaxDistance = 2;

    /// <summary>The candidate <paramref name="name"/> probably meant, or <see langword="null"/>.</summary>
    public static string? Find(string name, IEnumerable<string> candidates)
    {
        var found = Candidates(name, candidates);
        Recorder.Current?.Add(new SuggestedName(name, found));
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>
    /// The candidates <paramref name="name"/> may have meant: the one <see cref="Find"/> returns, or the tied ones
    /// (equal ignoring case, or at the same smallest distance within the rule); empty when none is close.
    /// </summary>
    internal static IReadOnlyList<string> Candidates(string name, IEnumerable<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(candidates);

        var distinct = candidates.Where(candidate => !string.IsNullOrEmpty(candidate)).Distinct(StringComparer.Ordinal).ToList();
        if (name.Length == 0 || distinct.Contains(name, StringComparer.Ordinal))
        {
            return [];
        }

        var sameLetters = distinct.Where(candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (sameLetters.Count != 0)
        {
            return sameLetters;
        }

        var best = new List<string>();
        var bestDistance = int.MaxValue;
        foreach (var candidate in distinct)
        {
            var distance = Distance(name.ToLowerInvariant(), candidate.ToLowerInvariant());
            if (distance < bestDistance)
            {
                best.Clear();
                best.Add(candidate);
                bestDistance = distance;
            }
            else if (distance == bestDistance)
            {
                best.Add(candidate);
            }
        }

        return bestDistance <= MaxDistance ? best : [];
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

    /// <summary>
    /// Records every name looked up on this thread while a parse runs, so the parse can turn a did-you-mean into a
    /// fix: the messages stay as they are, the names and candidates come from here.
    /// </summary>
    internal sealed class Recorder : IDisposable
    {
        [ThreadStatic]
        private static Recorder? _current;

        private readonly Recorder? _previous;
        private readonly List<SuggestedName> _names = [];

        private Recorder()
        {
            _previous = _current;
            _current = this;
        }

        public static Recorder? Current => _current;

        /// <summary>The names looked up so far, in order.</summary>
        public IReadOnlyList<SuggestedName> Names => _names;

        public static Recorder Start() => new();

        public void Add(SuggestedName name) => _names.Add(name);

        public void Dispose() => _current = _previous;
    }
}

/// <summary>An unknown <paramref name="Name"/> and the known names it may have meant (one: a suggestion; several: a tie).</summary>
internal sealed record SuggestedName(string Name, IReadOnlyList<string> Candidates);
