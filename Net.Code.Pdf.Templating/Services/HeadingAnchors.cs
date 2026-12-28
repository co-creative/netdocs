using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Gives every bound heading its id and checks the internal links (<c>#id</c>) of a bound document. An id written in
/// the template (<c>{#id}</c>) is kept; the others are derived from the heading's text as GitHub does (lower case,
/// punctuation removed, spaces as <c>-</c>) and made unique with <c>-1</c>, <c>-2</c>, ... in document order.
/// </summary>
internal static class HeadingAnchors
{
    /// <summary>The id of a heading whose text leaves nothing to derive one from.</summary>
    public const string EmptyId = "section";

    /// <summary>
    /// Sets <see cref="DocumentBlockSpec.Id"/> on every heading of <paramref name="blocks"/>, then checks that every
    /// internal link names a heading's id or one of <paramref name="otherIds"/>. <paramref name="error"/> makes the
    /// exception for a template line.
    /// </summary>
    public static void Resolve(
        IReadOnlyList<DocumentBlockSpec> blocks,
        Func<int, string, Exception> error,
        IReadOnlyCollection<string>? otherIds = null)
    {
        var used = new HashSet<string>(otherIds ?? [], StringComparer.Ordinal);
        var explicitLines = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var block in blocks.Where(IsHeading))
        {
            if (block.Id is not { } id)
            {
                continue;
            }

            if (explicitLines.TryGetValue(id, out var first))
            {
                throw error(block.Line, $"The heading id '{id}' is already the id of the heading at line {first}; ids must be unique.");
            }

            explicitLines[id] = block.Line;
            used.Add(id);
        }

        foreach (var block in blocks.Where(block => IsHeading(block) && block.Id is null))
        {
            var slug = Slug(block.Text ?? string.Empty);
            var id = slug;
            for (var suffix = 1; used.Contains(id); suffix++)
            {
                id = string.Create(CultureInfo.InvariantCulture, $"{slug}-{suffix}");
            }

            block.Id = id;
            used.Add(id);
        }

        foreach (var block in blocks)
        {
            foreach (var link in LinksOf(block).Where(MarkdownBodyCompiler.IsInternal))
            {
                var target = link[1..];
                if (!used.Contains(target))
                {
                    var known = blocks.Where(IsHeading).Select(heading => heading.Id!).ToArray();
                    var hint = NameSuggestion.Find(target, known) is { } suggestion
                        ? $" Did you mean '#{suggestion}'?"
                        : known.Length == 0 ? " The document has no headings." : string.Empty;
                    throw error(block.Line, $"Link to '{link}': no heading has the id '{target}'.{hint}");
                }
            }
        }
    }

    /// <summary>The id GitHub derives from a heading's text.</summary>
    public static string Slug(string text)
    {
        var slug = new StringBuilder(text.Length);
        foreach (var rune in text.Trim().EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (rune.Value == ' ')
            {
                slug.Append('-');
            }
            else if (rune.Value is '-' or '_' || Rune.IsLetterOrDigit(rune) ||
                     category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
            {
                slug.Append(Rune.ToLowerInvariant(rune).ToString());
            }
        }

        return slug.Length == 0 ? EmptyId : slug.ToString();
    }

    private static bool IsHeading(DocumentBlockSpec block) =>
        block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> LinksOf(DocumentBlockSpec block)
    {
        var spans = (block.Spans ?? []).Concat((block.CellSpans ?? []).SelectMany(row => row.SelectMany(cell => cell)));
        if (block.Columns is { } columns)
        {
            spans = spans.Concat(columns.SelectMany(column => column.HeaderSpans ?? []));
        }

        return spans.Select(span => span.Link).Append(block.Link).OfType<string>().Distinct(StringComparer.Ordinal);
    }
}
