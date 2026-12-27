using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The marks of the lists and block quotes around the placed blocks: an item's marker on its first line, and a quote's rule
/// or box along what it holds on each page. <c>bottomOf</c> gives the bottom of the flow content on a page index: above its
/// notes.
/// </summary>
internal sealed class ContainerMarks(
    PageCanvas canvas,
    StructureBuilder structure,
    ILayoutResources resources,
    double bodyLeft,
    double bodyWidth,
    double bodyTop,
    double baseFontSize,
    RgbColor textColor,
    RgbColor accent,
    Func<int, double> bottomOf)
{
    // List items whose marker is placed, and the rule of every open block quote on its current page, outermost
    // first (a list, so the rules are written in a fixed order).
    private readonly HashSet<LayoutContainer> _placedMarkers = new(ReferenceEqualityComparer.Instance);
    private readonly List<QuoteRule> _quoteRules = [];

    /// <summary>Lets the marker of an item that is placed again (a note's copy) print again.</summary>
    public void Forget(LayoutContainer container) => _placedMarkers.Remove(container);

    /// <summary>
    /// Records content of <paramref name="block"/> placed on the current page from <paramref name="top"/> to
    /// <paramref name="bottom"/>: the markers of the list items it starts go on the line at
    /// <paramref name="baseline"/>, and the rules of its block quotes reach over it.
    /// </summary>
    public void Placed(LayoutBlock block, double top, double bottom, double baseline)
    {
        var left = bodyLeft;
        var right = bodyLeft + bodyWidth;

        // An outer box reaches around the padding of the boxes inside it.
        var inner = block.Containers.Sum(container => container.Box?.Padding ?? 0);
        for (var level = 0; level < block.Containers.Count; level++)
        {
            var container = block.Containers[level];
            if (container.Kind == DocumentContainerKind.ListItem && container.Marker is { } marker && _placedMarkers.Add(container))
            {
                var markerSize = container.MarkerFontSize > 0 ? container.MarkerFontSize : baseFontSize;
                var runs = TextLayouter.Runs(new StyledText(marker, FontStyle.Regular), resources, markerSize);
                var width = runs[^1].Offset + runs[^1].Width;

                // The marker is the item's label, before its body whatever was placed first.
                var content = canvas.Node;
                canvas.Node = structure.ContainerNode(container, structure.ContainerParent(block.Containers, level)).AddFirst(StructureRole.Lbl);
                foreach (var (piece, offset, pieceWidth) in runs)
                {
                    canvas.Emit(new TextRun(piece.Text, piece.Style, markerSize, left + container.MarkerColumn - width + offset, baseline, pieceWidth, container.MarkerColor ?? textColor));
                }

                canvas.Node = content;
            }
            else if (container.Kind == DocumentContainerKind.Quote)
            {
                inner -= container.Box?.Padding ?? 0;
                var page = canvas.PageCount - 1;
                var index = _quoteRules.FindIndex(rule => ReferenceEquals(rule.Container, container));
                if (index >= 0 && _quoteRules[index].Page == page)
                {
                    _quoteRules[index] = _quoteRules[index] with { Bottom = Math.Max(_quoteRules[index].Bottom, bottom + inner) };
                }
                else
                {
                    var rule = new QuoteRule(container, page, left + (QuoteRuleWidth / 2), top - inner, bottom + inner)
                    {
                        Left = left,
                        Right = right,
                        ItemIndex = canvas.ItemsOn(page).Count,
                    };
                    if (index >= 0)
                    {
                        DrawQuoteRule(_quoteRules[index]);
                        _quoteRules[index] = rule;
                    }
                    else
                    {
                        _quoteRules.Add(rule);
                    }
                }
            }

            left += container.Indent;
            right -= container.RightIndent;
        }
    }

    // Draws the rules of the block quotes that end before block, which isn't inside them.
    public void Close(LayoutBlock block)
    {
        // Drawing a box moves the items of the quotes still open, so each rule is taken from the list as it is now.
        while (_quoteRules.FindIndex(rule => !block.Containers.Contains(rule.Container)) is var index and >= 0)
        {
            var rule = _quoteRules[index];
            _quoteRules.RemoveAt(index);
            DrawQuoteRule(rule);
        }
    }

    private void DrawQuoteRule(QuoteRule rule)
    {
        if (rule.Container.Box is not { } box)
        {
            canvas.Insert(rule.Page, canvas.ItemsOn(rule.Page).Count, [new LineItem(rule.X, rule.Top, rule.X, rule.Bottom, QuoteRuleWidth, accent)]);
            return;
        }

        // A boxed quote: under its text (inserted where its first item on the page went), the padding around it.
        var top = Math.Max(bodyTop, rule.Top - box.Padding);
        var bottom = Math.Min(bottomOf(rule.Page), rule.Bottom + box.Padding);
        var color = box.BorderColor ?? accent;
        var items = new List<LaidOutItem>();
        if (box.Background is { } fill)
        {
            items.Add(new RectangleItem(rule.Left, top, rule.Right - rule.Left, bottom - top, fill, null, 0));
        }

        switch (box.Border)
        {
            case QuoteBorder.Left:
                items.Add(new LineItem(rule.X, top, rule.X, bottom, QuoteRuleWidth, color));
                break;
            case QuoteBorder.Box:
                items.Add(new RectangleItem(rule.Left, top, rule.Right - rule.Left, bottom - top, null, color, QuoteRuleWidth / 2));
                break;
        }

        canvas.Insert(rule.Page, rule.ItemIndex, items);

        // The quotes still open on this page put their box later: their items moved along.
        for (var index = 0; index < _quoteRules.Count; index++)
        {
            if (_quoteRules[index] is var open && !ReferenceEquals(open, rule) && open.Page == rule.Page && open.ItemIndex >= rule.ItemIndex)
            {
                _quoteRules[index] = open with { ItemIndex = open.ItemIndex + items.Count };
            }
        }
    }

    /// <summary>Draws the rules of the quotes still open at the end of the document.</summary>
    public void CloseAll()
    {
        while (_quoteRules.Count > 0)
        {
            var rule = _quoteRules[0];
            _quoteRules.RemoveAt(0);
            DrawQuoteRule(rule);
        }
    }

    private sealed record QuoteRule(LayoutContainer Container, int Page, double X, double Top, double Bottom)
    {
        /// <summary>The left edge of the quote's box (points).</summary>
        public double Left { get; init; }

        /// <summary>The right edge of the quote's box (points).</summary>
        public double Right { get; init; }

        /// <summary>The index of the page's first item of the quote, where its box goes (under the text).</summary>
        public int ItemIndex { get; init; }
    }
}
