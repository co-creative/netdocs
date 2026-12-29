using System.Globalization;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Tables of contents: the entries as they are added, and their page numbers once every page is known.
/// </summary>
internal sealed class TocPlacer(LayoutContext layout)
{
    private readonly PageFlow _flow = layout.Flow;
    private readonly PageCanvas _canvas = layout.Canvas;
    private readonly BlockMeasurer _measurer = layout.Measurer;
    private readonly ILayoutResources _resources = layout.Resources;
    private readonly RgbColor _textColor = layout.TextColor;

    private readonly List<TocNumber> _tocNumbers = [];

    /// <summary>
    /// A table of contents: per entry its title, indented by level below the shallowest, wrapped before a column
    /// for the page number (as wide as the widest number), an entry kept on one page. The numbers are placed by
    /// <see cref="PlaceNumbers"/>, so the layout needs one pass.
    /// </summary>
    public void Add(TocBlock toc)
    {
        if (toc.Entries.Count == 0)
        {
            return;
        }

        var face = toc.Style.Face;
        var font = _resources.GetFont(face);
        var fontSize = toc.Style.FontSize;
        var metrics = LineMetrics.Of([], face, fontSize, _resources).At(toc.LineHeight, fontSize);
        var numberColumn = font.MeasureWidth(WidestPageNumber.ToString(CultureInfo.InvariantCulture), fontSize) + TocNumberGap;
        var shallowest = toc.Entries.Min(entry => entry.Level);
        var color = toc.Color ?? _textColor;
        var tocNode = _canvas.Node;
        foreach (var entry in toc.Entries)
        {
            var indent = (entry.Level - shallowest) * TocIndent;
            var width = Math.Max(MinimumContentWidth, _flow.Area.Width - indent - numberColumn);
            var lines = TextLayouter.Layout([new StyledText(entry.Text, face, "#" + entry.Id)], _resources.GetFont, fontSize, width, TextAlignment.Left, fallback: _measurer.Fallbacks);
            var height = lines.Count * metrics.LineHeight;
            var left = _flow.Area.LeftOf(indent, width);
            _flow.EnsureRoom(height);

            _canvas.Node = tocNode is null ? null : new StructureNode(StructureRole.TOCI, tocNode);
            var lineTop = _flow.Cursor;
            foreach (var line in lines)
            {
                lineTop = _flow.Cursor;
                _canvas.Extend(left, _flow.Cursor, width, metrics.LineHeight);
                layout.PlaceMarks(toc, _flow.Cursor, _flow.Cursor + metrics.LineHeight, _flow.Cursor + metrics.Ascent);
                _canvas.PlaceLine(line, metrics, face, fontSize, left, _flow.Cursor, color, color);
                _flow.Advance(metrics.LineHeight);
            }

            var part = _canvas.Part();
            _tocNumbers.Add(new TocNumber(_canvas.CurrentPage, entry.Id, _flow.Area, lineTop, metrics, face, fontSize, color, _canvas.Node, _canvas.Origin, part, part?.Items.Count ?? 0));
            _flow.Advance(TocEntrySpace);
        }

        _canvas.Node = tocNode;
        _flow.Advance(toc.SpaceAfter);
    }

    /// <summary>Places each entry's page number, at the end of its last line and linked to its heading, once every page is known.</summary>
    public void PlaceNumbers()
    {
        var pages = _canvas.Anchors.ToDictionary(anchor => anchor.Id, anchor => anchor.Page, StringComparer.Ordinal);
        var inserted = new Dictionary<PartBuilder, int>();
        foreach (var number in _tocNumbers)
        {
            if (!pages.TryGetValue(number.Id, out var page))
            {
                continue;
            }

            var text = page.ToString(CultureInfo.InvariantCulture);
            var width = _resources.GetFont(number.Face).MeasureWidth(text, number.FontSize);
            var x = number.Area.Align(TextAlignment.Right, width);
            _canvas.BandPage = number.Page;
            // A link is a Link element (PDF/UA-1 7.18.5), here in the entry's TOCI.
            _canvas.Node = number.Node is null ? null : new StructureNode(StructureRole.Link, number.Node);
            _canvas.Begin(number.Origin);
            if (number.Part is { } part)
            {
                // The number belongs to its entry's part of the report, after the entry's text.
                _canvas.Continue(part);
                inserted.TryGetValue(part, out var before);
                part.Extend(x + _canvas.ShiftOf(_canvas.CurrentPage), number.Top, width, number.Metrics.LineHeight);
                var at = number.ItemIndex + before;
                var count = part.Items.Count;
                _canvas.Emit(new TextRun(text, number.Face, number.FontSize, x, number.Top + number.Metrics.Ascent, width, number.Color)
                {
                    LineTop = number.Top,
                    LineHeight = number.Metrics.LineHeight,
                });
                _canvas.Emit(new LinkItem("#" + number.Id, x, number.Top, width, number.Metrics.LineHeight));
                var added = part.Items.GetRange(count, part.Items.Count - count);
                part.Items.RemoveRange(count, added.Count);
                part.Items.InsertRange(at, added);
                inserted[part] = before + added.Count;
            }
            else
            {
                _canvas.Emit(new TextRun(text, number.Face, number.FontSize, x, number.Top + number.Metrics.Ascent, width, number.Color)
                {
                    LineTop = number.Top,
                    LineHeight = number.Metrics.LineHeight,
                });
                _canvas.Emit(new LinkItem("#" + number.Id, x, number.Top, width, number.Metrics.LineHeight));
            }
        }

        _canvas.BandPage = null;
        _canvas.Node = null;
    }

    private sealed record TocNumber(
        int Page,
        string Id,
        FlowArea Area,
        double Top,
        LineMetrics Metrics,
        FontStyle Face,
        double FontSize,
        RgbColor Color,
        StructureNode? Node,
        Origin Origin,
        PartBuilder? Part,
        int ItemIndex);
}
