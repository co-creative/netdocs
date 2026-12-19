using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Validation;

/// <summary>
/// The PDF/UA rules a template can break before anything is bound (besides the fonts, which
/// <see cref="ArchivingValidator.ValidateFonts"/> checks): a document title, and headings that don't skip a level.
/// </summary>
internal static class AccessibilityValidator
{
    /// <summary>PDF/UA shows the document title instead of the file name, so the template needs <c>documentTitle</c>.</summary>
    public static IReadOnlyList<string> ValidateTitle(PdfAccessibility accessibility, string? documentTitleTemplate)
    {
        if (accessibility == PdfAccessibility.None || !string.IsNullOrWhiteSpace(documentTitleTemplate))
        {
            return [];
        }

        var level = PdfAccessibilityNames.ToDisplayName(accessibility);
        return
        [
            $"accessibility {level} requires a document title: set documentTitle in the front matter (a reader shows " +
            "it instead of the file name)."
        ];
    }

    /// <summary>
    /// Headings don't skip a level: the first is level 1 (<c>#</c>), and each later one goes at most one level deeper
    /// than the one before it (<c>#</c> then <c>###</c> skips a level); each error names the heading's line. Headings
    /// are taken in template order, through conditions, lists and quotes.
    /// </summary>
    public static IReadOnlyList<(string Message, int Line)> ValidateHeadings(
        PdfAccessibility accessibility,
        IReadOnlyList<MarkdownTemplateNode> nodes)
    {
        if (accessibility == PdfAccessibility.None)
        {
            return [];
        }

        var level = PdfAccessibilityNames.ToDisplayName(accessibility);
        var errors = new List<(string, int)>();
        int? previous = null;
        foreach (var heading in Headings(nodes))
        {
            if (previous is null && heading.Level > 1)
            {
                errors.Add((
                    $"The first heading is level {heading.Level} ('{new string('#', heading.Level)}'); {level} needs the " +
                    "first heading at level 1 ('#').",
                    heading.LineNumber));
            }
            else if (previous is { } before && heading.Level > before + 1)
            {
                errors.Add((
                    $"The level-{heading.Level} heading ('{new string('#', heading.Level)}') follows a level-{before} " +
                    $"heading and skips a level, which {level} doesn't allow; use '{new string('#', before + 1)}'.",
                    heading.LineNumber));
            }

            previous = heading.Level;
        }

        return errors;
    }

    private static IEnumerable<MarkdownHeadingNode> Headings(IEnumerable<MarkdownTemplateNode> nodes)
    {
        foreach (var node in nodes)
        {
            var nested = node switch
            {
                MarkdownHeadingNode heading => [heading],
                MarkdownIfNode condition => Headings(condition.Children),
                MarkdownQuoteNode quote => Headings(quote.Children),
                MarkdownListNode list => list.Items.SelectMany(item => Headings(item.Children)),
                _ => []
            };

            foreach (var heading in nested)
            {
                yield return heading;
            }
        }
    }
}
