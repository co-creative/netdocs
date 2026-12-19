using System.Text;

namespace Net.Code.Pdf.Commands;

/// <summary>
/// A unified diff of two texts, line by line (<c>---</c>/<c>+++</c> headers, <c>@@</c> hunks with three lines of
/// context), as <c>template fix --dry-run</c> prints it. Line breaks (<c>\r\n</c>, <c>\r</c>, <c>\n</c>) aren't part
/// of the compared lines; the output uses <c>\n</c>.
/// </summary>
internal static class UnifiedDiff
{
    private const int Context = 3;

    public static string Create(string before, string after, string oldName, string newName)
    {
        var a = Lines(before);
        var b = Lines(after);
        var ops = Compare(a, b);
        if (ops.All(op => op.Kind == ' '))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        builder.Append("--- ").Append(oldName).Append('\n');
        builder.Append("+++ ").Append(newName).Append('\n');

        var index = 0;
        while (index < ops.Count)
        {
            var change = ops.FindIndex(index, op => op.Kind != ' ');
            if (change < 0)
            {
                break;
            }

            var start = Math.Max(index, change - Context);
            var end = change;
            // Extend the hunk while the next change is within two contexts.
            while (true)
            {
                while (end < ops.Count && ops[end].Kind != ' ')
                {
                    end++;
                }

                var next = ops.FindIndex(end, op => op.Kind != ' ');
                if (next >= 0 && next - end <= 2 * Context)
                {
                    end = next;
                    continue;
                }

                end = Math.Min(ops.Count, end + Context);
                break;
            }

            var hunk = ops.GetRange(start, end - start);
            var oldStart = hunk[0].OldLine;
            var newStart = hunk[0].NewLine;
            var oldCount = hunk.Count(op => op.Kind != '+');
            var newCount = hunk.Count(op => op.Kind != '-');
            builder.Append($"@@ -{Range(oldStart, oldCount)} +{Range(newStart, newCount)} @@\n");
            foreach (var op in hunk)
            {
                builder.Append(op.Kind).Append(op.Text).Append('\n');
            }

            index = end;
        }

        return builder.ToString();
    }

    private static string Range(int start, int count) => count switch
    {
        0 => $"{start - 1},0",
        1 => $"{start}",
        _ => $"{start},{count}",
    };

    private static List<string> Lines(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    // A longest-common-subsequence walk; OldLine and NewLine are the 1-based lines each operation is at.
    private static List<(char Kind, string Text, int OldLine, int NewLine)> Compare(List<string> a, List<string> b)
    {
        var prefix = 0;
        while (prefix < a.Count && prefix < b.Count && a[prefix] == b[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < a.Count - prefix && suffix < b.Count - prefix && a[^(suffix + 1)] == b[^(suffix + 1)])
        {
            suffix++;
        }

        var n = a.Count - prefix - suffix;
        var m = b.Count - prefix - suffix;
        var lengths = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lengths[i, j] = a[prefix + i] == b[prefix + j]
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var ops = new List<(char, string, int, int)>();
        for (var k = 0; k < prefix; k++)
        {
            ops.Add((' ', a[k], k + 1, k + 1));
        }

        int x = 0, y = 0;
        while (x < n || y < m)
        {
            if (x < n && y < m && a[prefix + x] == b[prefix + y])
            {
                ops.Add((' ', a[prefix + x], prefix + x + 1, prefix + y + 1));
                x++;
                y++;
            }
            else if (x < n && (y == m || lengths[x + 1, y] >= lengths[x, y + 1]))
            {
                ops.Add(('-', a[prefix + x], prefix + x + 1, prefix + y + 1));
                x++;
            }
            else
            {
                ops.Add(('+', b[prefix + y], prefix + x + 1, prefix + y + 1));
                y++;
            }
        }

        for (var k = 0; k < suffix; k++)
        {
            ops.Add((' ', a[prefix + n + k], prefix + n + k + 1, prefix + m + k + 1));
        }

        return ops;
    }
}
