using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using static Net.Code.Pdf.Templating.Rendering.Layout.LayoutEngine;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The header, footer and page number of every page: the room they take from the body, the pages that leave them out, and
/// their text once the page count and the headings' pages are known.
/// </summary>
internal sealed class PageFurniture
{
    private readonly PageCanvas _canvas;
    private readonly BlockMeasurer _measurer;
    private readonly ILayoutResources _resources;
    private readonly double _bodyLeft;
    private readonly double _bodyWidth;
    private readonly string? _headerText;
    private readonly string? _footerText;
    private readonly string? _firstHeaderText;
    private readonly string? _firstFooterText;
    private readonly int _headerLineCount;
    private readonly int _footerTextLineCount;
    private readonly double _headerTop;
    private readonly double _footerBottom;
    private readonly IReadOnlyList<TextLine> _headerLines;
    private readonly IReadOnlyList<TextLine> _footerTextLines;
    private readonly IReadOnlyList<TextLine> _firstHeaderLines;
    private readonly IReadOnlyList<TextLine> _firstFooterTextLines;
    private readonly string _pageNumberText;

    // The bands each page keeps (a :::page directive, a blank page), and the headings in the order they were
    // placed, for {h1} and {h2} in the bands.
    private readonly List<PageBands> _pageBands = [];
    private readonly IReadOnlyDictionary<int, (int Level, string Text)> _headingTexts;
    private readonly HashSet<int> _placedHeadings = [];
    private readonly List<(int Page, int Level, string Text)> _headings = [];

    public PageFurniture(
        DocumentTemplateSpec spec,
        ILayoutResources resources,
        PageCanvas canvas,
        BlockMeasurer measurer,
        double bodyLeft,
        double bodyWidth,
        double pageHeight)
    {
        (_canvas, _measurer, _resources, _bodyLeft, _bodyWidth) = (canvas, measurer, resources, bodyLeft, bodyWidth);
        var marginTop = (spec.Page?.MarginTopCm ?? DefaultMarginCm) * Cm;
        var marginBottom = (spec.Page?.MarginBottomCm ?? DefaultMarginCm) * Cm;
        _headingTexts = spec.Blocks
            .Select((block, index) => (block, index))
            .Where(entry => entry.block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase) && entry.block.Level is 1 or 2 && entry.block.LeftCm is null)
            .ToDictionary(entry => entry.index, entry => (entry.block.Level!.Value, (entry.block.Text ?? string.Empty).Trim()));

        // Bands: header text at the top, footer text plus "page X / Y" at the bottom. The body keeps the
        // margins unless a band needs more room.
        var bandFont = resources.GetFont(FontStyle.Regular);
        var bandLineHeight = bandFont.LineHeight(BandFontSize);

        IReadOnlyList<TextLine> Band(string? text) => string.IsNullOrWhiteSpace(text) ? [] : measurer.BandLayout(text);

        // Page 1 has its own header and footer text when the theme sets one ("" leaves it out); the body keeps
        // room for the taller of the two, so every page has the same body.
        // A text with {h1}, {h2}, {page} or {pages} is laid out per page. The band reserves the lines of the text
        // with one-letter titles and the widest page numbers: a title that doesn't fit them is shortened, so the
        // body's height doesn't depend on the length of a heading.
        _headerText = spec.Theme?.HeaderText;
        _footerText = spec.Theme?.FooterText;
        _firstHeaderText = spec.Theme?.FirstPageHeaderText ?? _headerText;
        _firstFooterText = spec.Theme?.FirstPageFooterText ?? _footerText;
        var widest = (H1: "x", H2: "x", Page: WidestPageNumber, Pages: WidestPageNumber);
        int Reserved(string? text) => Band(text is null ? null : Resolve(text, widest)).Count;
        _headerLines = Band(_headerText);
        _footerTextLines = Band(_footerText);
        _firstHeaderLines = Band(_firstHeaderText);
        _firstFooterTextLines = Band(_firstFooterText);
        _headerLineCount = Math.Max(Reserved(_headerText), Reserved(_firstHeaderText));
        _footerTextLineCount = Math.Max(Reserved(_footerText), Reserved(_firstFooterText));
        var headerLineCount = _headerLineCount;

        _headerTop = Math.Min(MaxBandDistance, marginTop / 2);
        BodyTop = headerLineCount == 0
            ? marginTop
            : Math.Max(marginTop, _headerTop + (headerLineCount * bandLineHeight) + BandGap);

        // An empty pageNumberText leaves the page number out. The page count isn't known yet, so the band
        // reserves the lines of the text with the widest numbers it can show; it may wrap or contain line breaks.
        _pageNumberText = spec.Theme?.PageNumberText ?? DefaultPageNumberText;
        var pageNumberLines = string.IsNullOrWhiteSpace(_pageNumberText)
            ? 0
            : measurer.BandLayout(FormatPageNumber(_pageNumberText, WidestPageNumber, WidestPageNumber)).Count;

        _footerBottom = pageHeight - Math.Min(MaxBandDistance, marginBottom / 2);
        var footerHeight = (_footerTextLineCount + pageNumberLines) * bandLineHeight;
        BodyBottom = Math.Min(pageHeight - marginBottom, _footerBottom - footerHeight - BandGap);
    }

    /// <summary>The top of the body: below the header.</summary>
    public double BodyTop { get; }

    /// <summary>The bottom of the body: above the footer.</summary>
    public double BodyBottom { get; }

    /// <summary>Starts a page, with every band.</summary>
    public void AddPage() => _pageBands.Add(PageBands.All);

    /// <summary>Leaves the current page without any band: a blank page.</summary>
    public void LeaveOutAll() => _pageBands[^1] = PageBands.None;

    /// <summary>Whether page index <paramref name="page"/> is blank: it takes no repeated block either.</summary>
    public bool IsBlank(int page) => _pageBands[page] == PageBands.None;

    /// <summary>Notes a chapter or section title for {h1} and {h2}, on the page of its first line.</summary>
    public void HeadingPlaced(LayoutBlock block, int page)
    {
        if (block is TextBlock { Position: null } && _headingTexts.TryGetValue(block.Index, out var heading) && _placedHeadings.Add(block.Index))
        {
            _headings.Add((page, heading.Level, heading.Text));
        }
    }

    /// <summary>Places the bands of page index <paramref name="index"/>.</summary>
    public void Place(int index, int pageCount)
    {
        var bands = _pageBands[index];
        var bandFont = _resources.GetFont(FontStyle.Regular);
        var bandLineHeight = bandFont.LineHeight(BandFontSize);
        _canvas.Begin(new Origin(LayoutBlockKind.Header, null, [], null));
        var headerLines = bands.Header
            ? BandLines(index == 0 ? _firstHeaderText : _headerText, index == 0 ? _firstHeaderLines : _headerLines, index, pageCount, _headerLineCount, bandFont)
            : [];
        PlaceLines(headerLines, bandFont, FontStyle.Regular, BandFontSize, _bodyLeft, _headerTop, RgbColor.Gray);

        var pageNumber = string.IsNullOrWhiteSpace(_pageNumberText) || !bands.Footer || !bands.PageNumber
            ? []
            : _measurer.BandLayout(FormatPageNumber(_pageNumberText, index + 1, pageCount));
        var footerText = bands.Footer
            ? BandLines(index == 0 ? _firstFooterText : _footerText, index == 0 ? _firstFooterTextLines : _footerTextLines, index, pageCount, _footerTextLineCount, bandFont)
            : [];
        var footerLines = footerText.Concat(pageNumber).ToArray();
        var footerTop = _footerBottom - (footerLines.Length * bandLineHeight);
        _canvas.Begin(new Origin(LayoutBlockKind.Footer, null, [], null));
        PlaceLines(footerLines, bandFont, FontStyle.Regular, BandFontSize, _bodyLeft, footerTop, RgbColor.Gray);
    }

    // The bands a :::page directive or a heading leaves out on the current page.
    public void LeaveOut(PageBandsBlock bands) => _pageBands[^1] = _pageBands[^1] with
    {
        Header = _pageBands[^1].Header && bands.Header,
        Footer = _pageBands[^1].Footer && bands.Footer,
        PageNumber = _pageBands[^1].PageNumber && bands.PageNumber,
    };

    private static bool HasTokens(string? text) =>
        text is not null && (text.Contains("{h1}", StringComparison.Ordinal) || text.Contains("{h2}", StringComparison.Ordinal) ||
                             text.Contains("{page}", StringComparison.Ordinal) || text.Contains("{pages}", StringComparison.Ordinal));

    private static string Resolve(string text, (string H1, string H2, int Page, int Pages) values) =>
        FormatPageNumber(
            text.Replace("{h1}", values.H1, StringComparison.Ordinal).Replace("{h2}", values.H2, StringComparison.Ordinal),
            values.Page,
            values.Pages);

    /// <summary>
    /// A band's lines on page index <paramref name="page"/>, its tokens resolved: a title too long for the lines
    /// the band reserved is shortened, the longer of the two first, and ends in an ellipsis.
    /// </summary>
    private IReadOnlyList<TextLine> BandLines(string? text, IReadOnlyList<TextLine> fixedLines, int page, int pageCount, int reserved, IFontMetrics font)
    {
        if (!HasTokens(text))
        {
            return fixedLines;
        }

        var ellipsis = font.CanRender('\u2026') || _resources.Fallback(FontStyle.Regular, '\u2026') is not null ? "\u2026" : "...";
        var h1 = HeadingOn(page, 1);
        var h2 = HeadingOn(page, 2);
        var (shortH1, shortH2) = (h1, h2);
        while (true)
        {
            var resolved = Resolve(text!, (Shortened(h1, shortH1), Shortened(h2, shortH2), page + 1, pageCount));
            var lines = string.IsNullOrWhiteSpace(resolved) ? [] : _measurer.BandLayout(resolved);
            if (lines.Count <= reserved || (shortH1.Length == 0 && shortH2.Length == 0))
            {
                return lines.Count <= reserved ? lines : lines.Take(reserved).ToArray();
            }

            if (shortH1.Length >= shortH2.Length)
            {
                shortH1 = DropLast(shortH1);
            }
            else
            {
                shortH2 = DropLast(shortH2);
            }
        }

        string Shortened(string full, string kept) => kept.Length == full.Length ? full : kept.TrimEnd() + ellipsis;

        static string DropLast(string value) =>
            value.Length >= 2 && char.IsLowSurrogate(value[^1]) && char.IsHighSurrogate(value[^2]) ? value[..^2] : value[..^1];
    }

    /// <summary>
    /// The title for {h1} or {h2} on page index <paramref name="page"/>: the first heading of that level on the
    /// page, else the last one before it; a level-1 heading clears the level-2 title.
    /// </summary>
    private string HeadingOn(int page, int level)
    {
        var onPage = _headings.Where(heading => heading.Page == page).ToArray();
        if (onPage.FirstOrDefault(heading => heading.Level == level) is { Text: { } first })
        {
            return first;
        }

        if (level == 2 && onPage.Any(heading => heading.Level == 1))
        {
            return string.Empty;
        }

        var before = _headings.LastOrDefault(heading => heading.Page < page && heading.Level <= level);
        return before.Text is { } text && before.Level == level ? text : string.Empty;
    }

    private void PlaceLines(
        IReadOnlyList<TextLine> lines,
        IFontMetrics font,
        FontStyle style,
        double fontSize,
        double left,
        double top,
        RgbColor color)
    {
        var lineHeight = font.LineHeight(fontSize);
        for (var i = 0; i < lines.Count; i++)
        {
            var lineTop = top + (i * lineHeight);
            _canvas.Extend(left, lineTop, _bodyWidth, lineHeight);
            _canvas.PlaceLine(lines[i], new LineMetrics(lineHeight, font.Ascent * fontSize), style, fontSize, left, lineTop, color, color);
        }
    }

    /// <summary>The bands a page keeps.</summary>
    private readonly record struct PageBands(bool Header, bool Footer, bool PageNumber)
    {
        public static PageBands All => new(true, true, true);

        public static PageBands None => new(false, false, false);
    }
}
