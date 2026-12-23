using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Rendering.Reporting;

/// <summary>
/// Builds the <see cref="LayoutReport"/> of a laid-out document: from the same <see cref="LaidOutDocument"/> the
/// painter writes, so the report's pages, boxes and text are those of the PDF.
/// </summary>
internal static class LayoutReportBuilder
{
    // Runs on one baseline closer than this are one piece of text (no space between them).
    private const double Adjacent = 0.01;

    public static LayoutReport Build(LaidOutDocument document, string template, string? record)
    {
        ArgumentNullException.ThrowIfNull(document);

        var pages = document.Pages
            .Select(page => new LayoutReportPage(page.Number, page.Blocks.Select(BuildBlock).ToArray()))
            .ToArray();
        return new LayoutReport(template, record, document.PageWidth, document.PageHeight, pages, document.Events);
    }

    private static LayoutReportBlock BuildBlock(PlacedBlock block)
    {
        var runs = block.Items.OfType<TextRun>().ToArray();
        var dataPaths = block.DataPaths
            .Concat(runs.SelectMany(run => run.Segments).Select(segment => segment.DataPath))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return new LayoutReportBlock(
            block.Kind,
            block.Line,
            block.Box,
            JoinText(runs),
            dataPaths,
            runs.Select(run => new LayoutTextRun(
                run.Text,
                new LayoutBox(run.X, run.LineTop, run.Width, run.LineHeight),
                run.FontSize,
                run.Style.Bold,
                run.Style.Italic,
                run.Style.Code,
                run.Segments)).ToArray())
        {
            Row = block.Row
        };
    }

    /// <summary>
    /// The text of runs in the order they were written: a run that continues the previous one on its baseline follows
    /// it directly, a run further along the same baseline after a space (unless the previous run ends with one, as the
    /// words of a justified line do), and a run on another line after <c>\n</c>. A raised run (a footnote reference)
    /// has its own baseline but the line top of its line.
    /// </summary>
    internal static string JoinText(IReadOnlyList<TextRun> runs)
    {
        var text = new System.Text.StringBuilder();
        TextRun? previous = null;
        foreach (var run in runs)
        {
            if (previous is not null)
            {
                var sameLine = Math.Abs(run.Baseline - previous.Baseline) <= Adjacent ||
                    (run.LineHeight > 0 && Math.Abs(run.LineTop - previous.LineTop) <= Adjacent &&
                        Math.Abs(run.LineHeight - previous.LineHeight) <= Adjacent);
                if (!sameLine)
                {
                    text.Append('\n');
                }
                else if (Math.Abs(run.X - (previous.X + previous.Width)) > Adjacent && !previous.Text.EndsWith(' '))
                {
                    text.Append(' ');
                }
            }

            text.Append(run.Text);
            previous = run;
        }

        return text.ToString();
    }
}
