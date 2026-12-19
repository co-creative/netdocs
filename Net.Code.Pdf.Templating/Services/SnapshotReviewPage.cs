using System.Globalization;
using System.Net;
using System.Text;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>A page for the review page: its state, the approved and received SVG (when there are) and its layout events.</summary>
internal sealed record ReviewPage(
    string FileName,
    SnapshotState State,
    byte[]? Approved,
    byte[]? Received,
    IReadOnlyList<LayoutEvent> Events);

/// <summary>
/// Writes <c>review.html</c>: a static page with inline CSS and a few lines of script and no external resources. Each
/// page is embedded as a data URI image (so the approved and received SVGs, with their fonts, can't affect each
/// other). Per changed page: approved and received side by side and an overlay of the two with
/// <c>mix-blend-mode: difference</c> (identical parts are black, differences light up; a click shows the pages in
/// turn), and the layout events of the page. Added and removed pages show the page they have; unchanged pages are
/// listed folded.
/// </summary>
internal static class SnapshotReviewPage
{
    private const string Style = """
        body{font-family:system-ui,sans-serif;margin:1.5rem;color:#1d1d1f;background:#f4f4f6}
        h1{font-size:1.4rem}h2{font-size:1.05rem;margin:0 0 .5rem}
        .page{background:#fff;border:1px solid #d0d0d7;border-radius:6px;padding:1rem;margin:0 0 1.5rem}
        .state{display:inline-block;font-size:.8rem;padding:.1rem .5rem;border-radius:1rem;margin-left:.5rem;color:#fff}
        .changed{background:#b35c00}.added{background:#1f7a3a}.removed{background:#a51d2d}.unchanged{background:#6b6b76}
        .panels{display:flex;gap:1rem;flex-wrap:wrap;align-items:flex-start}
        figure{margin:0;flex:1 1 18rem;max-width:32rem}figcaption{font-size:.85rem;color:#55555f;margin-bottom:.25rem}
        figure img{width:100%;border:1px solid #d0d0d7;display:block;background:#fff}
        .overlay{position:relative;cursor:pointer}.overlay img+img{position:absolute;inset:0;mix-blend-mode:difference}
        .overlay.flip img+img{mix-blend-mode:normal}
        ul.events{font-size:.85rem;margin:.75rem 0 0;padding-left:1.25rem}
        .note{font-size:.85rem;color:#55555f}
        """;

    // Clicking an overlay switches between the difference and the received page on top of the approved one.
    private const string Script = """
        document.querySelectorAll('.overlay').forEach(function (o) {
          o.addEventListener('click', function () { o.classList.toggle('flip'); });
        });
        """;

    public static string Write(IReadOnlyList<ReviewPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);

        var counts = Enum.GetValues<SnapshotState>()
            .Select(state => (State: state, Count: pages.Count(page => page.State == state)))
            .ToArray();
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>Snapshot review</title>\n<style>\n")
            .Append(Style).Append("</style>\n</head>\n<body>\n<h1>Snapshot review</h1>\n<p>");
        html.Append(string.Join(", ", counts.Select(count => string.Create(CultureInfo.InvariantCulture, $"{count.Count} {Name(count.State)}"))));
        html.Append(".</p>\n<p class=\"note\">Approve the received pages with <code>template snapshot ... --approve</code>. ")
            .Append("Text in the PDF standard fonts (Helvetica, Times, Courier) shows in the browser's generic fonts here: ")
            .Append("positions and widths are exact, glyph shapes are not. Declared fonts are embedded.</p>\n");

        foreach (var page in pages.Where(page => page.State != SnapshotState.Unchanged))
        {
            WritePage(html, page);
        }

        var unchanged = pages.Where(page => page.State == SnapshotState.Unchanged).ToArray();
        if (unchanged.Length != 0)
        {
            html.Append("<details class=\"page\">\n<summary>")
                .Append(unchanged.Length.ToString(CultureInfo.InvariantCulture)).Append(" unchanged page(s)</summary>\n<ul>\n");
            foreach (var page in unchanged)
            {
                html.Append("<li>").Append(Encode(page.FileName)).Append("</li>\n");
            }

            html.Append("</ul>\n</details>\n");
        }

        html.Append("<script>\n").Append(Script).Append("</script>\n</body>\n</html>\n");
        return html.ToString();
    }

    private static void WritePage(StringBuilder html, ReviewPage page)
    {
        var state = Name(page.State);
        html.Append("<section class=\"page\">\n<h2>").Append(Encode(page.FileName))
            .Append("<span class=\"state ").Append(state).Append("\">").Append(state).Append("</span></h2>\n<div class=\"panels\">\n");
        if (page.Approved is not null)
        {
            Figure(html, "approved", page.Approved);
        }

        if (page.Received is not null)
        {
            Figure(html, "received", page.Received);
        }

        if (page.Approved is not null && page.Received is not null)
        {
            html.Append("<figure>\n<figcaption>difference (click to compare)</figcaption>\n<div class=\"overlay\">")
                .Append("<img alt=\"approved\" src=\"").Append(DataUri(page.Approved)).Append("\">")
                .Append("<img alt=\"received\" src=\"").Append(DataUri(page.Received)).Append("\"></div>\n</figure>\n");
        }

        html.Append("</div>\n");
        if (page.Events.Count != 0)
        {
            html.Append("<ul class=\"events\">\n");
            foreach (var layoutEvent in page.Events)
            {
                html.Append("<li><strong>").Append(Encode(LayoutReportJson.EventName(layoutEvent.Type))).Append("</strong>");
                if (layoutEvent.Line is { } line)
                {
                    html.Append(" (line ").Append(line.ToString(CultureInfo.InvariantCulture)).Append(')');
                }

                html.Append(": ").Append(Encode(layoutEvent.Message)).Append("</li>\n");
            }

            html.Append("</ul>\n");
        }

        html.Append("</section>\n");
    }

    private static void Figure(StringBuilder html, string caption, byte[] svg)
    {
        html.Append("<figure>\n<figcaption>").Append(caption).Append("</figcaption>\n<img alt=\"").Append(caption)
            .Append("\" src=\"").Append(DataUri(svg)).Append("\">\n</figure>\n");
    }

    private static string DataUri(byte[] svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(svg);

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    private static string Name(SnapshotState state) => state switch
    {
        SnapshotState.Unchanged => "unchanged",
        SnapshotState.Changed => "changed",
        SnapshotState.Added => "added",
        _ => "removed",
    };
}
