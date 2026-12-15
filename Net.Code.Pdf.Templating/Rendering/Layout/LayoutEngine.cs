using System.Globalization;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// Lays out a bound document: flow blocks top to bottom across pages inside the margins, positioned blocks at
/// their absolute position on the current page, then the header and footer bands (with the page number line,
/// <c>theme.pageNumberText</c>) once the page count is known. Needs only font metrics and image sizes, so it is tested without writing a PDF.
/// </summary>
internal static class LayoutEngine
{
    public const double Cm = LayoutBlockMapper.PointsPerCentimeter;

    public const double DefaultMarginCm = 1.8;
    public const double DefaultFontSize = 10;
    public const double BandFontSize = 9;

    /// <summary>Header and footer bands sit at most this far from the page edge (the previous MigraDoc default).</summary>
    public const double MaxBandDistance = 1.25 * Cm;

    /// <summary>Minimum space between a band and the body.</summary>
    public const double BandGap = 0.2 * Cm;

    public const double TableSpaceAfter = 0.2 * Cm;
    public const double ImageSpaceAfter = 0.2 * Cm;
    public const double DividerSpaceBefore = 0.1 * Cm;
    public const double DividerSpaceAfter = 0.2 * Cm;
    public const double DividerThickness = 1;
    public const double TableBorderWidth = 0.5;
    public const double FrameBorderWidth = 0.5;

    /// <summary>The space between a code block's background edge and its text.</summary>
    public const double CodePadding = 0.15 * Cm;

    /// <summary>Tab stops in code blocks, in characters.</summary>
    public const int CodeTabSize = 4;

    public static RgbColor CodeBackground { get; } = new(242, 242, 242);

    /// <summary>The rule along a block quote's left side.</summary>
    public const double QuoteRuleWidth = 1.5;

    /// <summary>The narrowest content a block may keep inside its lists and quotes.</summary>
    public const double MinimumContentWidth = 1 * Cm;
    public const double CellHorizontalPadding = 0.12 * Cm;
    public const double HeaderRowVerticalPadding = 0.12 * Cm;
    public const double BodyRowVerticalPadding = 0.1 * Cm;

    /// <summary>The face of a table's header row (inline styles add to it).</summary>
    private static readonly FontStyle HeaderFace = new(Bold: true, Italic: false);

    /// <summary>The smallest width given to a table column without a declared width.</summary>
    public const double MinimumAutoColumnWidth = 1.5 * Cm;

    public static RgbColor ZebraColor { get; } = new(248, 248, 248);

    /// <summary>The page number line when <c>theme.pageNumberText</c> is not set.</summary>
    public const string DefaultPageNumberText = "{page} / {pages}";

    /// <summary>Replaces the <c>{page}</c> and <c>{pages}</c> tokens of a page number text.</summary>
    public static string FormatPageNumber(string text, int page, int pages)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text
            .Replace("{page}", page.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{pages}", pages.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private const double Tolerance = 1e-6;

    // The page number used to measure the page number band before the page count is known.
    private const int WidestPageNumber = 99999;

    /// <summary>Lays out every block; <paramref name="cancellationToken"/> is checked before every block.</summary>
    public static LaidOutDocument Layout(
        DocumentTemplateSpec spec,
        ILayoutResources resources,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(resources);

        var state = new LayoutState(spec, resources);
        var blocks = LayoutBlockMapper.Map(spec.Blocks, state.BaseFontSize, resources.GetFont(FontStyle.Regular));
        for (var index = 0; index < blocks.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state.Add(blocks[index], blocks, index);
        }

        return state.Finish();
    }

    public static (double Width, double Height) ResolvePageSize(string? size)
    {
        return size?.Equals("Letter", StringComparison.OrdinalIgnoreCase) == true
            ? (612, 792)
            : (21.0 * Cm, 29.7 * Cm);
    }

    /// <summary>Column widths: declared widths, the rest shared, all scaled down when they exceed the width.</summary>
    public static IReadOnlyList<double> ResolveColumnWidths(IReadOnlyList<TableColumn> columns, double availableWidth)
    {
        ArgumentNullException.ThrowIfNull(columns);

        var fixedTotal = columns.Sum(column => column.Width ?? 0);
        var autoCount = columns.Count(column => column.Width is null);
        var autoWidth = autoCount > 0
            ? Math.Max(MinimumAutoColumnWidth, (availableWidth - fixedTotal) / autoCount)
            : 0;

        var widths = columns.Select(column => column.Width ?? autoWidth).ToArray();
        var total = widths.Sum();
        if (total > availableWidth)
        {
            var scale = availableWidth / total;
            for (var i = 0; i < widths.Length; i++)
            {
                widths[i] *= scale;
            }
        }

        return widths;
    }

    /// <summary>The image size in points: declared width/height, the aspect ratio kept unless disabled.</summary>
    public static (double Width, double Height) ResolveImageSize(
        double? width,
        double? height,
        bool keepAspectRatio,
        double naturalWidth,
        double naturalHeight)
    {
        // Without a declared size, the natural size: one point per pixel (72 dpi) for PNG and JPEG, the SVG's own size.

        if (width is { } w && height is { } h)
        {
            if (!keepAspectRatio)
            {
                return (w, h);
            }

            // Both given and the ratio kept: the largest size that fits the box.
            var scale = Math.Min(w / naturalWidth, h / naturalHeight);
            return (naturalWidth * scale, naturalHeight * scale);
        }

        if (width is { } widthOnly)
        {
            return (widthOnly, widthOnly * naturalHeight / naturalWidth);
        }

        if (height is { } heightOnly)
        {
            return (heightOnly * naturalWidth / naturalHeight, heightOnly);
        }

        return (naturalWidth, naturalHeight);
    }

    private sealed class LayoutState
    {
        private readonly ILayoutResources _resources;
        private readonly List<List<LaidOutItem>> _pages = [];
        private readonly RgbColor _accent;
        private readonly double _pageWidth;
        private readonly double _pageHeight;
        private readonly double _marginRight;
        private readonly double _left;
        private readonly double _width;
        private readonly double _top;
        private readonly double _bottom;
        private readonly double _headerTop;
        private readonly double _footerBottom;
        private readonly IReadOnlyList<TextLine> _headerLines;
        private readonly IReadOnlyList<TextLine> _footerTextLines;
        private readonly string _pageNumberText;
        private double _cursor;

        // The flow block being added: its left edge and width inside its lists and quotes.
        private double _frameLeft;
        private double _frameWidth;

        // List items whose marker is placed, and the rule of every open block quote on its current page, outermost
        // first (a list, so the rules are written in a fixed order).
        private readonly HashSet<LayoutContainer> _placedMarkers = new(ReferenceEqualityComparer.Instance);
        private readonly List<QuoteRule> _quoteRules = [];

        public LayoutState(DocumentTemplateSpec spec, ILayoutResources resources)
        {
            _resources = resources;
            BaseFontSize = spec.Theme?.FontSize is > 0 ? spec.Theme.FontSize.Value : DefaultFontSize;
            _accent = RgbColor.ParseOrDefault(spec.Theme?.AccentColor, RgbColor.DefaultAccent);

            (_pageWidth, _pageHeight) = ResolvePageSize(spec.Page?.Size);
            var marginTop = (spec.Page?.MarginTopCm ?? DefaultMarginCm) * Cm;
            var marginBottom = (spec.Page?.MarginBottomCm ?? DefaultMarginCm) * Cm;
            _marginRight = (spec.Page?.MarginRightCm ?? DefaultMarginCm) * Cm;
            _left = (spec.Page?.MarginLeftCm ?? DefaultMarginCm) * Cm;
            _width = Math.Max(1, _pageWidth - _left - _marginRight);

            // Bands: header text at the top, footer text plus "page X / Y" at the bottom. The body keeps the
            // margins unless a band needs more room.
            var bandFont = resources.GetFont(FontStyle.Regular);
            var bandLineHeight = bandFont.LineHeight(BandFontSize);

            _headerLines = string.IsNullOrWhiteSpace(spec.Theme?.HeaderText)
                ? []
                : TextLayouter.Layout(spec.Theme.HeaderText, bandFont, BandFontSize, _width, TextAlignment.Center);
            _footerTextLines = string.IsNullOrWhiteSpace(spec.Theme?.FooterText)
                ? []
                : TextLayouter.Layout(spec.Theme.FooterText, bandFont, BandFontSize, _width, TextAlignment.Center);

            _headerTop = Math.Min(MaxBandDistance, marginTop / 2);
            _top = _headerLines.Count == 0
                ? marginTop
                : Math.Max(marginTop, _headerTop + (_headerLines.Count * bandLineHeight) + BandGap);

            // An empty pageNumberText leaves the page number out. The page count isn't known yet, so the band
            // reserves the lines of the text with the widest numbers it can show; it may wrap or contain line breaks.
            _pageNumberText = spec.Theme?.PageNumberText ?? DefaultPageNumberText;
            var pageNumberLines = string.IsNullOrWhiteSpace(_pageNumberText)
                ? 0
                : TextLayouter.Layout(
                    FormatPageNumber(_pageNumberText, WidestPageNumber, WidestPageNumber),
                    bandFont,
                    BandFontSize,
                    _width,
                    TextAlignment.Center).Count;

            _footerBottom = _pageHeight - Math.Min(MaxBandDistance, marginBottom / 2);
            var footerHeight = (_footerTextLines.Count + pageNumberLines) * bandLineHeight;
            _bottom = Math.Min(_pageHeight - marginBottom, _footerBottom - footerHeight - BandGap);

            if (_bottom - _top < 1)
            {
                throw new InvalidOperationException(
                    "The page margins, header and footer leave no room for content.");
            }

            NewPage();
        }

        public double BaseFontSize { get; }

        private List<LaidOutItem> Items => _pages[^1];

        private double ContentHeight => _bottom - _top;

        private bool AtPageTop => _cursor <= _top + Tolerance;

        /// <summary>Adds <paramref name="block"/>, which is <paramref name="blocks"/>[<paramref name="index"/>].</summary>
        public void Add(LayoutBlock block, IReadOnlyList<LayoutBlock> blocks, int index)
        {
            (_frameLeft, _frameWidth) = FrameOf(block);
            CloseQuoteRules(block);
            AddSpaceBefore(block);
            switch (block)
            {
                case TextBlock { Position: { } position } text:
                    AddPositionedText(text, position);
                    break;
                case TextBlock { KeepTogether: true } heading:
                    AddFlowText(heading, KeepWithNextHeight(blocks, index));
                    break;
                case TextBlock text:
                    AddFlowText(text, keepWithNext: null);
                    break;
                case TableBlock table:
                    AddTable(table);
                    break;
                case ImageBlock { Position: { } position } image:
                    AddPositionedImage(image, position);
                    break;
                case ImageBlock image:
                    AddFlowImage(image);
                    break;
                case DividerBlock divider:
                    AddDivider(divider);
                    break;
                case SpacerBlock spacer:
                    _cursor = Math.Min(_bottom, _cursor + spacer.Height);
                    break;
                case PageBreakBlock:
                    NewPage();
                    break;
                case EmptyItemBlock empty:
                    AddEmptyItem(empty);
                    break;
                case CodeBlock code:
                    AddCode(code);
                    break;
                default:
                    throw new InvalidOperationException($"blocks[{block.Index}] has an unsupported block type.");
            }
        }

        // Blank-line space: none at the top of a page; when it doesn't fit, the page ends and the block starts the next.
        private void AddSpaceBefore(LayoutBlock block)
        {
            var space = SpaceBeforeOf(block);
            if (space <= 0 || AtPageTop)
            {
                return;
            }

            if (_cursor + space >= _bottom - Tolerance)
            {
                NewPage();
                return;
            }

            _cursor += space;
        }

        // Positioned blocks don't move the cursor, and a page break starts a page anyway.
        private static double SpaceBeforeOf(LayoutBlock block) =>
            block is PageBreakBlock or TextBlock { Position: not null } or ImageBlock { Position: not null } ? 0 : block.SpaceBefore;

        public LaidOutDocument Finish()
        {
            foreach (var rule in _quoteRules)
            {
                DrawQuoteRule(rule);
            }

            _quoteRules.Clear();

            var bandFont = _resources.GetFont(FontStyle.Regular);
            var bandLineHeight = bandFont.LineHeight(BandFontSize);
            var pageCount = _pages.Count;
            var pages = new List<LaidOutPage>(pageCount);

            for (var index = 0; index < pageCount; index++)
            {
                var items = _pages[index];

                PlaceLines(items, _headerLines, bandFont, FontStyle.Regular, BandFontSize, _left, _headerTop, RgbColor.Gray);

                var pageNumber = string.IsNullOrWhiteSpace(_pageNumberText)
                    ? []
                    : TextLayouter.Layout(
                        FormatPageNumber(_pageNumberText, index + 1, pageCount),
                        bandFont,
                        BandFontSize,
                        _width,
                        TextAlignment.Center);
                var footerLines = _footerTextLines.Concat(pageNumber).ToArray();
                var footerTop = _footerBottom - (footerLines.Length * bandLineHeight);
                PlaceLines(items, footerLines, bandFont, FontStyle.Regular, BandFontSize, _left, footerTop, RgbColor.Gray);

                pages.Add(new LaidOutPage(index + 1, items));
            }

            return new LaidOutDocument(_pageWidth, _pageHeight, pages);
        }

        private void NewPage()
        {
            _pages.Add([]);
            _cursor = _top;
        }

        /// <summary>The left edge and width of a flow block inside its lists and quotes.</summary>
        private (double Left, double Width) FrameOf(LayoutBlock block)
        {
            var indent = block.Indent;
            if (indent <= 0)
            {
                return (_left, _width);
            }

            if (_width - indent < MinimumContentWidth - Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] is indented {indent / Cm:0.##} cm by its lists and quotes, which leaves less " +
                    $"than {MinimumContentWidth / Cm:0.##} cm of the {_width / Cm:0.##} cm body width for its content.");
            }

            return (_left + indent, _width - indent);
        }

        /// <summary>
        /// Records content of <paramref name="block"/> placed on the current page from <paramref name="top"/> to
        /// <paramref name="bottom"/>: the markers of the list items it starts go on the line at
        /// <paramref name="baseline"/>, and the rules of its block quotes reach over it.
        /// </summary>
        private void Placed(LayoutBlock block, double top, double bottom, double baseline)
        {
            var left = _left;
            foreach (var container in block.Containers)
            {
                if (container.Kind == DocumentContainerKind.ListItem && container.Marker is { } marker && _placedMarkers.Add(container))
                {
                    var font = _resources.GetFont(FontStyle.Regular);
                    var width = font.MeasureWidth(marker, BaseFontSize);
                    Items.Add(new TextRun(marker, FontStyle.Regular, BaseFontSize, left + container.MarkerColumn - width, baseline, width, RgbColor.Black));
                }
                else if (container.Kind == DocumentContainerKind.Quote)
                {
                    var page = _pages.Count - 1;
                    var index = _quoteRules.FindIndex(rule => ReferenceEquals(rule.Container, container));
                    if (index >= 0 && _quoteRules[index].Page == page)
                    {
                        _quoteRules[index] = _quoteRules[index] with { Bottom = Math.Max(_quoteRules[index].Bottom, bottom) };
                    }
                    else
                    {
                        var rule = new QuoteRule(container, page, left + (QuoteRuleWidth / 2), top, bottom);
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
            }
        }

        // Draws the rules of the block quotes that end before block, which isn't inside them.
        private void CloseQuoteRules(LayoutBlock block)
        {
            foreach (var rule in _quoteRules.Where(rule => !block.Containers.Contains(rule.Container)).ToArray())
            {
                DrawQuoteRule(rule);
                _quoteRules.Remove(rule);
            }
        }

        private void DrawQuoteRule(QuoteRule rule) =>
            _pages[rule.Page].Add(new LineItem(rule.X, rule.Top, rule.X, rule.Bottom, QuoteRuleWidth, _accent));

        // The baseline of a block's first line when it isn't text (an image, a divider, a table row).
        private double MarkerBaseline(double top) => top + (_resources.GetFont(FontStyle.Regular).Ascent * BaseFontSize);

        private static FontStyle CodeStyle => new(Bold: false, Italic: false, Code: true);

        /// <summary>
        /// A code block: its source lines (tabs expanded) broken at the character that no longer fits, never justified.
        /// Each page's part gets the background, drawn before its text, and splits between lines.
        /// </summary>
        private void AddCode(CodeBlock block)
        {
            var font = _resources.GetFont(CodeStyle);
            var lineHeight = font.LineHeight(block.FontSize);
            var ascent = font.Ascent * block.FontSize;
            if ((2 * CodePadding) + lineHeight > ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] code at {block.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm tall; a " +
                    $"line does not fit on a page ({ContentHeight / Cm:0.##} cm available).");
            }

            var lines = BreakCodeLines(block.Text, font, block.FontSize, Math.Max(1, _frameWidth - (2 * CodePadding)));
            var next = 0;
            while (next < lines.Count)
            {
                if (!AtPageTop && _cursor + (2 * CodePadding) + lineHeight > _bottom + Tolerance)
                {
                    NewPage();
                }

                var count = Math.Clamp((int)Math.Floor((_bottom - _cursor - (2 * CodePadding) + Tolerance) / lineHeight), 1, lines.Count - next);
                var height = (2 * CodePadding) + (count * lineHeight);
                Placed(block, _cursor, _cursor + height, _cursor + CodePadding + ascent);
                Items.Add(new RectangleItem(_frameLeft, _cursor, _frameWidth, height, CodeBackground, null, 0));
                for (var i = 0; i < count; i++)
                {
                    var (text, width) = lines[next + i];
                    if (text.Length != 0)
                    {
                        var baseline = _cursor + CodePadding + (i * lineHeight) + ascent;
                        Items.Add(new TextRun(text, CodeStyle, block.FontSize, _frameLeft + CodePadding, baseline, width, RgbColor.Black));
                    }
                }

                next += count;
                _cursor += height;
                if (next < lines.Count)
                {
                    NewPage();
                }
            }

            _cursor += block.SpaceAfter;
        }

        // The lines of a code block with their widths: one per source line (at least one; \r\n, \r and \n all end a
        // line), each broken where the next character no longer fits (a line keeps at least one character).
        private static List<(string Text, double Width)> BreakCodeLines(string text, IFontMetrics font, double fontSize, double width)
        {
            var lines = new List<(string, double)>();
            var line = new System.Text.StringBuilder();
            // A bound value may hold Windows or old Mac line breaks: each starts a line, never a printed character.
            foreach (var source in text.ReplaceLineEndings("\n").Split('\n'))
            {
                var lineWidth = 0d;
                var column = 0;
                foreach (var rune in source.EnumerateRunes())
                {
                    var piece = rune.Value == '\t' ? new string(' ', CodeTabSize - (column % CodeTabSize)) : rune.ToString();
                    foreach (var character in piece.EnumerateRunes())
                    {
                        var advance = font.MeasureWidth(character.ToString(), fontSize);
                        if (line.Length != 0 && lineWidth + advance > width + Tolerance)
                        {
                            lines.Add((line.ToString(), lineWidth));
                            line.Clear();
                            lineWidth = 0;
                        }

                        line.Append(character.ToString());
                        lineWidth += advance;
                        column++;
                    }
                }

                lines.Add((line.ToString(), lineWidth));
                line.Clear();
            }

            return lines;
        }

        private void AddEmptyItem(EmptyItemBlock block)
        {
            var lineHeight = _resources.GetFont(FontStyle.Regular).LineHeight(block.FontSize);
            if (!AtPageTop && _cursor + lineHeight > _bottom + Tolerance)
            {
                NewPage();
            }

            Placed(block, _cursor, _cursor + lineHeight, MarkerBaseline(_cursor));
            _cursor += lineHeight + block.SpaceAfter;
        }

        /// <summary>
        /// The room a flow heading at <paramref name="index"/> needs below the cursor to stay on the current page: its
        /// lines and space after, plus the first line of the next flow block (a paragraph line, a table's header and
        /// first row, an image, a divider). Following headings and spacers count in full, so a run of headings moves
        /// with the block after it; positioned blocks are skipped. Null when nothing follows before a page break or
        /// the end.
        /// </summary>
        private double? KeepWithNextHeight(IReadOnlyList<LayoutBlock> blocks, int index)
        {
            var total = 0d;
            for (var i = index; i < blocks.Count; i++)
            {
                if (i > index)
                {
                    total += SpaceBeforeOf(blocks[i]);
                }

                switch (blocks[i])
                {
                    case TextBlock { Position: not null }:
                    case ImageBlock { Position: not null }:
                        continue;
                    case TextBlock { KeepTogether: true } heading:
                    {
                        var (lines, metrics) = MeasureText(heading, FrameOf(heading).Width);
                        total += (lines.Count * metrics.LineHeight) + heading.SpaceAfter;
                        continue;
                    }
                    case TextBlock paragraph:
                    {
                        var (lines, metrics) = MeasureText(paragraph, FrameOf(paragraph).Width);
                        return lines.Count == 0 ? null : total + metrics.LineHeight;
                    }
                    case TableBlock table:
                        return total + MeasureTableStart(table, FrameOf(table).Width);
                    case ImageBlock image:
                        return total + ResolveFlowImageSize(image, FrameOf(image).Width).Height;
                    case EmptyItemBlock empty:
                        return total + _resources.GetFont(FontStyle.Regular).LineHeight(empty.FontSize);
                    case CodeBlock code:
                        return total + (2 * CodePadding) + _resources.GetFont(CodeStyle).LineHeight(code.FontSize);
                    case DividerBlock:
                        return total + DividerSpaceBefore + DividerThickness;
                    case SpacerBlock spacer:
                        total += spacer.Height;
                        continue;
                    default:
                        return null;
                }
            }

            return null;
        }

        private (IReadOnlyList<TextLine> Lines, LineMetrics Metrics) MeasureText(TextBlock block, double width)
        {
            var lines = TextLayouter.Layout(block.Spans, _resources.GetFont, block.Style.FontSize, width, block.Alignment);
            return (lines, LineMetrics.Of(block, _resources));
        }

        // A table's header row (when shown) and first row: what has to fit before the table starts on a page.
        private double MeasureTableStart(TableBlock table, double width)
        {
            var widths = ResolveColumnWidths(table.Columns, width);
            var header = table.HeaderRow
                ? LayoutRow(
                    table.Columns.Select(column => column.Header).ToArray(),
                    table.Columns,
                    widths,
                    HeaderFace,
                    HeaderRowVerticalPadding).Height
                : 0;
            var firstRow = table.Rows.Count != 0
                ? LayoutRow(table.Rows[0], table.Columns, widths, FontStyle.Regular, BodyRowVerticalPadding).Height
                : 0;
            return header + firstRow;
        }

        private void AddFlowText(TextBlock block, double? keepWithNext)
        {
            var (lines, metrics) = MeasureText(block, _frameWidth);
            var lineHeight = metrics.LineHeight;

            if (lines.Count != 0 && lineHeight > ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] text at {block.Style.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm " +
                    $"tall; a line does not fit on a page ({ContentHeight / Cm:0.##} cm available).");
            }

            // Headings move to the next page as a whole, and with the first line of the next block when that fits on
            // an empty page (otherwise moving wouldn't help); paragraphs split between lines.
            if (block.KeepTogether && !AtPageTop)
            {
                var needed = keepWithNext is { } withNext && withNext <= ContentHeight + Tolerance
                    ? withNext
                    : lines.Count * lineHeight;
                if (_cursor + needed > _bottom + Tolerance)
                {
                    NewPage();
                }
            }

            foreach (var line in lines)
            {
                if (!AtPageTop && _cursor + lineHeight > _bottom + Tolerance)
                {
                    NewPage();
                }

                Placed(block, _cursor, _cursor + lineHeight, _cursor + metrics.Ascent);
                PlaceLine(Items, line, metrics, block.Style.Face, block.Style.FontSize, _frameLeft, _cursor, RgbColor.Black, _accent);
                _cursor += lineHeight;
            }

            _cursor += block.SpaceAfter;
        }

        private void AddPositionedText(TextBlock block, FramePosition position)
        {
            var frameWidth = position.Width ?? Math.Max(Cm, _pageWidth - position.Left - _marginRight);
            var textWidth = Math.Max(1, frameWidth - (2 * position.Padding));
            var (lines, metrics) = MeasureText(block, textWidth);
            var textHeight = lines.Count * metrics.LineHeight;

            if (position.Border)
            {
                var frameHeight = position.Height ?? (textHeight + (2 * position.Padding));
                Items.Add(new RectangleItem(
                    position.Left,
                    position.Top,
                    frameWidth,
                    frameHeight,
                    null,
                    RgbColor.Black,
                    FrameBorderWidth));
            }

            for (var i = 0; i < lines.Count; i++)
            {
                PlaceLine(
                    Items,
                    lines[i],
                    metrics,
                    block.Style.Face,
                    block.Style.FontSize,
                    position.Left + position.Padding,
                    position.Top + position.Padding + (i * metrics.LineHeight),
                    RgbColor.Black,
                    _accent);
            }
        }

        // A flow image's size, narrowed to the body width.
        private (double Width, double Height) ResolveFlowImageSize(ImageBlock block, double frameWidth)
        {
            var info = _resources.GetImage(block.ImagePath);
            var (width, height) = ResolveImageSize(block.Width, block.Height, block.KeepAspectRatio, info.NaturalWidth, info.NaturalHeight);

            if (width > frameWidth)
            {
                height = block.KeepAspectRatio ? height * frameWidth / width : height;
                width = frameWidth;
            }

            return (width, height);
        }

        private void AddFlowImage(ImageBlock block)
        {
            var (width, height) = ResolveFlowImageSize(block, _frameWidth);

            if (height > ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] image '{block.ImagePath}' is {height / Cm:0.##} cm tall and does not fit " +
                    $"on a page ({ContentHeight / Cm:0.##} cm available).");
            }

            if (!AtPageTop && _cursor + height > _bottom + Tolerance)
            {
                NewPage();
            }

            var x = block.Alignment switch
            {
                TextAlignment.Center => _frameLeft + ((_frameWidth - width) / 2),
                TextAlignment.Right => _frameLeft + _frameWidth - width,
                _ => _frameLeft
            };

            Placed(block, _cursor, _cursor + height, MarkerBaseline(_cursor));
            Items.Add(new ImageItem(block.ImagePath, x, _cursor, width, height));
            _cursor += height + ImageSpaceAfter;
        }

        private void AddPositionedImage(ImageBlock block, FramePosition position)
        {
            var info = _resources.GetImage(block.ImagePath);
            var (width, height) = ResolveImageSize(block.Width, block.Height, block.KeepAspectRatio, info.NaturalWidth, info.NaturalHeight);
            Items.Add(new ImageItem(block.ImagePath, position.Left, position.Top, width, height));
        }

        private void AddDivider(DividerBlock block)
        {
            _cursor += DividerSpaceBefore;
            if (!AtPageTop && _cursor + DividerThickness > _bottom + Tolerance)
            {
                NewPage();
            }

            var y = _cursor + (DividerThickness / 2);
            Items.Add(new LineItem(_frameLeft, y, _frameLeft + _frameWidth, y, DividerThickness, _accent));
            Placed(block, _cursor, _cursor + DividerThickness, MarkerBaseline(_cursor));
            _cursor += DividerThickness + DividerSpaceAfter;
        }

        private void AddTable(TableBlock table)
        {
            var widths = ResolveColumnWidths(table.Columns, _frameWidth);

            RowLayout? header = null;
            if (table.HeaderRow)
            {
                header = LayoutRow(
                    table.Columns.Select(column => column.Header).ToArray(),
                    table.Columns,
                    widths,
                    HeaderFace,
                    HeaderRowVerticalPadding);
                if (header.Height > ContentHeight + Tolerance)
                {
                    throw new InvalidOperationException(
                        $"Table blocks[{table.Index}] header row is {header.Height / Cm:0.##} cm tall and does not fit on " +
                        $"a page ({ContentHeight / Cm:0.##} cm available).");
                }
            }

            var headerHeight = header?.Height ?? 0;
            var available = ContentHeight - headerHeight;
            var rows = new List<RowLayout>(table.Rows.Count);
            for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
            {
                var row = LayoutRow(table.Rows[rowIndex], table.Columns, widths, FontStyle.Regular, BodyRowVerticalPadding);
                if (row.Height > available + Tolerance)
                {
                    var below = header is null ? string.Empty : " below the header row";
                    throw new InvalidOperationException(
                        $"Table blocks[{table.Index}] row {rowIndex + 1} is {row.Height / Cm:0.##} cm tall and does not " +
                        $"fit on a page{below} ({available / Cm:0.##} cm available).");
                }

                rows.Add(row);
            }

            // The header row starts every page part of the table and must be followed by at least one row.
            var firstRowHeight = rows.Count != 0 ? rows[0].Height : 0;
            if (!AtPageTop && _cursor + headerHeight + firstRowHeight > _bottom + Tolerance)
            {
                NewPage();
            }

            var partStart = true;
            if (header is not null)
            {
                PlaceRow(table, header, widths, HeaderFace, _accent, RgbColor.White, RgbColor.White, HeaderRowVerticalPadding, table.Borders, partStart);
                partStart = false;
            }

            for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                if (_cursor + rows[rowIndex].Height > _bottom + Tolerance)
                {
                    NewPage();
                    partStart = true;
                    if (header is not null)
                    {
                        PlaceRow(table, header, widths, HeaderFace, _accent, RgbColor.White, RgbColor.White, HeaderRowVerticalPadding, table.Borders, partStart);
                        partStart = false;
                    }
                }

                RgbColor? fill = table.Zebra && rowIndex % 2 == 1 ? ZebraColor : null;
                PlaceRow(table, rows[rowIndex], widths, FontStyle.Regular, fill, RgbColor.Black, _accent, BodyRowVerticalPadding, table.Borders, partStart);
                partStart = false;
            }

            _cursor += TableSpaceAfter;
        }

        // The row's lines share one height and ascent: the largest over the row's face and the faces its cells use.
        private RowLayout LayoutRow(
            IReadOnlyList<IReadOnlyList<StyledText>> values,
            IReadOnlyList<TableColumn> columns,
            IReadOnlyList<double> widths,
            FontStyle face,
            double verticalPadding)
        {
            var cells = new IReadOnlyList<TextLine>[columns.Count];
            var maxLines = 1;

            for (var column = 0; column < columns.Count; column++)
            {
                var value = column < values.Count ? values[column] : [];
                var cellWidth = Math.Max(1, widths[column] - (2 * CellHorizontalPadding));
                cells[column] = TextLayouter.Layout(value, _resources.GetFont, BaseFontSize, cellWidth, columns[column].Alignment);
                maxLines = Math.Max(maxLines, cells[column].Count);
            }

            var metrics = LineMetrics.Of(values.SelectMany(cell => cell).Select(span => span.Style).Append(face), BaseFontSize, _resources);
            var height = (maxLines * metrics.LineHeight) + (2 * verticalPadding);
            return new RowLayout(cells, metrics, height);
        }

        private void PlaceRow(
            TableBlock table,
            RowLayout row,
            IReadOnlyList<double> widths,
            FontStyle style,
            RgbColor? fill,
            RgbColor textColor,
            RgbColor linkColor,
            double verticalPadding,
            TableBorders borders,
            bool firstOnPage)
        {
            var tableWidth = widths.Sum();
            var left = _frameLeft;
            if (fill is { } fillColor)
            {
                Items.Add(new RectangleItem(left, _cursor, tableWidth, row.Height, fillColor, null, 0));
            }

            if (borders == TableBorders.Rows)
            {
                // A rule above the first row of every page part and under every row.
                if (firstOnPage)
                {
                    Items.Add(new LineItem(left, _cursor, left + tableWidth, _cursor, TableBorderWidth, RgbColor.Black));
                }

                var bottom = _cursor + row.Height;
                Items.Add(new LineItem(left, bottom, left + tableWidth, bottom, TableBorderWidth, RgbColor.Black));
            }

            var x = left;
            for (var column = 0; column < widths.Count; column++)
            {
                var lines = row.Cells[column];
                for (var i = 0; i < lines.Count; i++)
                {
                    var top = _cursor + verticalPadding + (i * row.Metrics.LineHeight);
                    PlaceLine(Items, lines[i], row.Metrics, style, BaseFontSize, x + CellHorizontalPadding, top, textColor, linkColor);
                }

                if (borders == TableBorders.Grid)
                {
                    Items.Add(new RectangleItem(x, _cursor, widths[column], row.Height, null, RgbColor.Black, TableBorderWidth));
                }

                x += widths[column];
            }

            Placed(table, _cursor, _cursor + row.Height, MarkerBaseline(_cursor + verticalPadding));
            _cursor += row.Height;
        }

        private static void PlaceLines(
            List<LaidOutItem> items,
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
                PlaceLine(items, lines[i], new LineMetrics(lineHeight, font.Ascent * fontSize), style, fontSize, left, top + (i * lineHeight), color, color);
            }
        }

        private static void PlaceLine(
            List<LaidOutItem> items,
            TextLine line,
            LineMetrics metrics,
            FontStyle style,
            double fontSize,
            double left,
            double top,
            RgbColor color,
            RgbColor linkColor)
        {
            var baseline = top + metrics.Ascent;
            foreach (var segment in line.Segments)
            {
                items.Add(new TextRun(
                    segment.Text,
                    segment.Style ?? style,
                    fontSize,
                    left + segment.Offset,
                    baseline,
                    segment.Width,
                    segment.Link is null ? color : linkColor));
            }

            // One clickable area per run of neighbouring segments with the same link, over the line's height.
            for (var i = 0; i < line.Segments.Count; i++)
            {
                if (line.Segments[i].Link is not { } link)
                {
                    continue;
                }

                var first = line.Segments[i];
                while (i + 1 < line.Segments.Count && line.Segments[i + 1].Link == link)
                {
                    i++;
                }

                var last = line.Segments[i];
                items.Add(new LinkItem(link, left + first.Offset, top, last.Offset + last.Width - first.Offset, metrics.LineHeight));
            }
        }

        /// <summary>
        /// The line height and ascent (points) of a text block: the largest over the faces its spans use, so a line
        /// mixing faces never overlaps the next. Text in one face keeps that face's metrics.
        /// </summary>
        private readonly record struct LineMetrics(double LineHeight, double Ascent)
        {
            public static LineMetrics Of(TextBlock block, ILayoutResources resources) =>
                Of(block.Spans.Select(span => span.Style).Append(block.Style.Face), block.Style.FontSize, resources);

            public static LineMetrics Of(IEnumerable<FontStyle> faces, double fontSize, ILayoutResources resources)
            {
                var fonts = faces.Distinct().Select(resources.GetFont).ToArray();
                return new LineMetrics(
                    fonts.Max(font => font.LineHeight(fontSize)),
                    fonts.Max(font => font.Ascent * fontSize));
            }
        }

        private sealed record QuoteRule(LayoutContainer Container, int Page, double X, double Top, double Bottom);

        private sealed record RowLayout(IReadOnlyList<IReadOnlyList<TextLine>> Cells, LineMetrics Metrics, double Height);
    }
}
