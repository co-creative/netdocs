namespace Net.Code.Pdf.Templating.Rendering.Reporting;

/// <summary>
/// Keeps <see cref="SourceSegment"/>s in step with the text they describe while binding and layout cut, join and
/// rewrite it. Neighbouring segments with the same data path are merged, so a value broken into words and joined
/// again into one run is one segment. Text is never split for segments: they only describe it.
/// </summary>
internal static class SourceSegments
{
    /// <summary>The segments of pieces of text joined in order; each piece gives its length and its own segments.</summary>
    public static IReadOnlyList<SourceSegment> Concat(IEnumerable<(int Length, IReadOnlyList<SourceSegment> Segments)> pieces)
    {
        List<SourceSegment>? result = null;
        var offset = 0;
        foreach (var (length, segments) in pieces)
        {
            for (var i = 0; i < segments.Count; i++)
            {
                var segment = segments[i];
                result ??= [];
                Add(result, segment.Offset + offset, segment.Length, segment);
            }

            offset += length;
        }

        return Compact(result);
    }

    /// <summary>The segments of the characters <paramref name="start"/> (inclusive) to <paramref name="end"/> (exclusive).</summary>
    public static IReadOnlyList<SourceSegment> Slice(IReadOnlyList<SourceSegment> segments, int start, int end)
    {
        if (segments.Count == 0)
        {
            return [];
        }

        List<SourceSegment>? result = null;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            var from = Math.Max(start, segment.Offset);
            var to = Math.Min(end, segment.Offset + segment.Length);
            if (from < to)
            {
                result ??= [];
                Add(result, from - start, to - from, segment);
            }
        }

        return Compact(result);
    }

    /// <summary>
    /// The text rewritten character by character: <paramref name="rewrite"/> gives, for each character, the text that
    /// replaces it (empty to drop it); the replacement takes the character's data path.
    /// </summary>
    public static (string Text, IReadOnlyList<SourceSegment> Segments) Rewrite(
        string text,
        IReadOnlyList<SourceSegment> segments,
        Func<string, int, string> rewrite)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        List<SourceSegment>? result = null;
        for (var index = 0; index < text.Length; index++)
        {
            var replacement = rewrite(text, index);
            if (replacement.Length != 0 && SegmentAt(segments, index) is { } segment)
            {
                result ??= [];
                Add(result, builder.Length, replacement.Length, segment);
            }

            builder.Append(replacement);
        }

        return (builder.ToString(), Compact(result));
    }

    /// <summary>The data path of the character at <paramref name="index"/>, or <see langword="null"/> for fixed text.</summary>
    public static string? PathAt(IReadOnlyList<SourceSegment> segments, int index) => SegmentAt(segments, index)?.DataPath;

    /// <summary>The segments with their data paths as text, for what outlives the render (<see cref="DeferredPath"/>).</summary>
    public static IReadOnlyList<SourceSegment> Settle(IReadOnlyList<SourceSegment> segments) =>
        segments.Any(segment => segment.IsDeferred)
            ? [.. segments.Select(segment => new SourceSegment(segment.Offset, segment.Length, segment.DataPath))]
            : segments;

    private static SourceSegment? SegmentAt(IReadOnlyList<SourceSegment> segments, int index)
    {
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (index >= segment.Offset && index < segment.Offset + segment.Length)
            {
                return segment;
            }
        }

        return null;
    }

    // Kept with every run of text, and one segment is by far the most common: that needs no list with room to grow.
    private static IReadOnlyList<SourceSegment> Compact(List<SourceSegment>? segments) => segments switch
    {
        null => [],
        [var only] => [only],
        _ => segments
    };

    // A segment for the range, with the data path of source.
    private static void Add(List<SourceSegment> result, int offset, int length, SourceSegment source)
    {
        if (result is [.., var last] && last.Offset + last.Length == offset && last.HasPathOf(source))
        {
            result[^1] = last with { Length = last.Length + length };
            return;
        }

        result.Add(source.Offset == offset && source.Length == length ? source : source with { Offset = offset, Length = length });
    }
}
