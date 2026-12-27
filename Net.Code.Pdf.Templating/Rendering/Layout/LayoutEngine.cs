using System.Globalization;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Reporting;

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

    /// <summary>How far a table of contents indents an entry per level below the shallowest.</summary>
    public const double TocIndent = 0.5 * Cm;

    /// <summary>The least space between an entry's title and its page number.</summary>
    public const double TocNumberGap = 0.3 * Cm;

    /// <summary>The space after each entry of a table of contents.</summary>
    public const double TocEntrySpace = 0.05 * Cm;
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

    /// <summary>Notes at the bottom of a page: the space above their rule, its thickness and length, and the space below it.</summary>
    public const double NotesSpaceBefore = 0.3 * Cm;

    public const double NotesRuleThickness = 0.5;

    public const double NotesRuleWidth = 4 * Cm;

    public const double NotesSpaceAfterRule = 0.12 * Cm;

    private const double NotesOverhead = NotesSpaceBefore + NotesRuleThickness + NotesSpaceAfterRule;

    private const double Tolerance = 1e-6;

    /// <summary>The fewest lines of a split paragraph on each page.</summary>
    private const int LinesPerPage = 2;

    /// <summary>A paragraph of up to this many lines isn't split: neither part would keep two lines.</summary>
    private const int WholeLines = (2 * LinesPerPage) - 1;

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
        var blocks = LayoutBlockMapper.Map(spec.Blocks, state.BaseFontSize, resources.GetFont(FontStyle.Regular), spec.Styles, spec.Theme?.LineHeight, resources);
        if (blocks.Any(block => block is TextBlock { PageNote: true }))
        {
            state.SetNotes(blocks.OfType<TextBlock>().Where(block => block.PageNote));
            blocks = blocks.Where(block => block is not TextBlock { PageNote: true }).ToArray();
        }

        state.SetColumns(blocks);
        for (var index = 0; index < blocks.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state.Add(blocks[index], blocks, index);
        }

        var headings = blocks
            .OfType<TextBlock>()
            .Where(block => block is { HeadingLevel: > 0, Anchor: not null, Position: null })
            .Select(block => new LaidOutHeading(block.HeadingLevel, string.Concat(block.Spans.Where(span => !span.Superscript).Select(span => span.Text)).Trim(), block.Anchor!))
            .ToArray();
        return state.Finish() with { Headings = headings, OutlineLevels = spec.OutlineLevels };
    }

    private const double Mm = Cm / 10;
    private const double Inch = 72;

    /// <summary>The smallest and largest page side (cm) that <c>page.width</c> and <c>page.height</c> take.</summary>
    public const double MinimumPageCm = 5;

    public const double MaximumPageCm = 200;

    private static readonly (string Name, double Width, double Height)[] PageSizes =
    [
        ("A3", 297 * Mm, 420 * Mm),
        ("A4", 210 * Mm, 297 * Mm),
        ("A5", 148 * Mm, 210 * Mm),
        ("A6", 105 * Mm, 148 * Mm),
        ("B5", 176 * Mm, 250 * Mm),
        ("Letter", 8.5 * Inch, 11 * Inch),
        ("Legal", 8.5 * Inch, 14 * Inch),
        ("Executive", 7.25 * Inch, 10.5 * Inch),
    ];

    /// <summary>The names <c>page.size</c> takes.</summary>
    public static IReadOnlyList<string> PageSizeNames { get; } = PageSizes.Select(size => size.Name).ToArray();

    /// <summary>The size of a named page (case-insensitive) in points, or null for an unknown name.</summary>
    public static (double Width, double Height)? NamedPageSize(string name) =>
        PageSizes.FirstOrDefault(size => size.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) is { Name: not null } found
            ? (found.Width, found.Height)
            : null;

    public static (double Width, double Height) ResolvePageSize(string? size) =>
        (size is null ? null : NamedPageSize(size)) ?? (21.0 * Cm, 29.7 * Cm);

    /// <summary>The page size in points: <c>page.width</c> and <c>page.height</c>, else <c>page.size</c>.</summary>
    public static (double Width, double Height) ResolvePageSize(DocumentPageSpec? page) =>
        page is { WidthCm: { } width, HeightCm: { } height }
            ? (width * Cm, height * Cm)
            : ResolvePageSize(page?.Size);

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
        private readonly RgbColor _text;
        private readonly double _pageWidth;
        private readonly double _pageHeight;
        private readonly double _marginRight;
        private readonly double _left;

        // Facing pages: how far the flow content and the bands of an even page move right (0 without facing pages),
        // and whether what is being placed is positioned in page coordinates (never moved).
        private readonly double _mirrorShift;
        private bool _absolute;

        // The bands each page keeps (a :::page directive, a blank page), and the headings in the order they were
        // placed, for {h1} and {h2} in the bands.
        private readonly List<PageBands> _pageBands = [];
        private readonly IReadOnlyDictionary<int, (int Level, string Text)> _headingTexts;
        private readonly HashSet<int> _placedHeadings = [];

        // The rows of columns by their first and by their last block, and the one being placed on its page.
        private readonly Dictionary<int, ColumnsRow> _rows = [];
        private readonly Dictionary<int, ColumnsRow> _rowEnds = [];
        private ColumnsRow? _columns;
        private readonly List<(int Page, int Level, string Text)> _headings = [];
        private readonly string? _headerText;
        private readonly string? _footerText;
        private readonly string? _firstHeaderText;
        private readonly string? _firstFooterText;
        private readonly int _headerLineCount;
        private readonly int _footerTextLineCount;
        private readonly double _width;
        private readonly double _top;
        private readonly double _bottom;
        private readonly double _headerTop;
        private readonly double _footerBottom;
        private readonly IReadOnlyList<TextLine> _headerLines;
        private readonly IReadOnlyList<TextLine> _footerTextLines;
        private readonly IReadOnlyList<TextLine> _firstHeaderLines;
        private readonly IReadOnlyList<TextLine> _firstFooterTextLines;
        private readonly List<RepeatedBlock> _repeated = [];
        private readonly string _pageNumberText;
        private double _cursor;

        // The padding of the boxed quotes around the block being added, kept free at the top and the bottom of every
        // page part, and where the current page's content starts (below that padding).
        private double _boxPadding;
        private double _contentTop;

        // Whether the layout started the current page itself, not the template: a spacer at its top is left out.
        private bool _startedByLayout;

        // Where the spacers at the top of the current page end, while nothing else is on it.
        private double _spacersEnd;

        // Floating images that didn't fit on their page, for the top of the next, in order; and the index of the last block
        // that moved away with one.
        private readonly Queue<FloatingImage> _floats = [];

        // The level of the last heading: the section a float=section belongs to; 0 before the first heading.
        private int _section;

        // Whether a block with a fixed position is on the current page, one that isn't on the later pages too.
        private bool _hasPositioned;
        private int _floated = -1;
        private bool _placingFloats;

        // The flow block being added: its left edge and width inside its lists and quotes.
        private double _frameLeft;
        private double _frameWidth;

        // List items whose marker is placed, and the rule of every open block quote on its current page, outermost
        // first (a list, so the rules are written in a fixed order).
        private readonly HashSet<LayoutContainer> _placedMarkers = new(ReferenceEqualityComparer.Instance);
        private readonly List<QuoteRule> _quoteRules = [];

        // For the layout report: every page's block parts, the events, what is being placed and its part on the page.
        private readonly List<List<PartBuilder>> _parts = [];
        private readonly List<LayoutEvent> _events = [];
        private Origin _origin = Origin.None;

        // The line of the block being measured: a heading measures the blocks it stays with as well.
        private int _measuredLine;
        private PartBuilder? _part;
        private int? _bandPage;

        // The logical structure (tagged PDF): the element content items go to (null: page furniture), the elements of
        // block quotes and list items, the list element of each list, the body of each list item, and the link the
        // last placed line ended in (a link that wraps stays one element).
        private readonly DocumentStructure _structure = new();
        private StructureNode? _node;
        private readonly Dictionary<LayoutContainer, StructureNode> _containerNodes = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, StructureNode> _listNodes = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<StructureNode, StructureNode> _itemBodies = new(ReferenceEqualityComparer.Instance);
        private (StructureNode Node, string Uri)? _openLink;

        // The page numbers of the tables of contents, written once every heading's page is known.
        private readonly List<TocNumber> _tocNumbers = [];

        // The destinations placed so far, in order, and their ids (the first place of an id wins).
        private readonly List<LayoutAnchor> _anchors = [];
        private readonly HashSet<string> _anchorIds = new(StringComparer.Ordinal);

        // Notes at the bottom of the pages: every note by its id, those placed on the current page, how often each was
        // placed and the destination of its last copy, each page's parts of notes and the height they take, and what is
        // left of the notes that didn't fit, for the next page.
        private readonly Dictionary<string, TextBlock> _notes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PageNote> _measuredNotes = new(StringComparer.Ordinal);
        private readonly HashSet<string> _placedNotes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (int Count, string Anchor)> _noteCopies = new(StringComparer.Ordinal);
        private readonly List<List<NotePart>> _pageNotes = [];
        private readonly List<double> _notesHeights = [];
        private readonly List<NotePart> _carriedNotes = [];

        // theme.hyphenate and the language of 'true'.
        private readonly string? _hyphenate;
        private readonly CultureInfo _culture;

        public LayoutState(DocumentTemplateSpec spec, ILayoutResources resources)
        {
            _resources = resources;
            _hyphenate = spec.Theme?.Hyphenate;
            _culture = spec.Culture;
            BaseFontSize = spec.Theme?.FontSize is > 0 ? spec.Theme.FontSize.Value : DefaultFontSize;
            _accent = RgbColor.ParseOrDefault(spec.Theme?.AccentColor, RgbColor.DefaultAccent);
            _text = RgbColor.ParseOrDefault(spec.Theme?.TextColor, RgbColor.Black);

            (_pageWidth, _pageHeight) = ResolvePageSize(spec.Page);
            var marginTop = (spec.Page?.MarginTopCm ?? DefaultMarginCm) * Cm;
            var marginBottom = (spec.Page?.MarginBottomCm ?? DefaultMarginCm) * Cm;
            _marginRight = (spec.Page?.MarginRightCm ?? DefaultMarginCm) * Cm;
            _left = (spec.Page?.MarginLeftCm ?? DefaultMarginCm) * Cm;
            _width = Math.Max(1, _pageWidth - _left - _marginRight);
            _mirrorShift = spec.Page?.FacingPages == true ? _marginRight - _left : 0;
            _headingTexts = spec.Blocks
                .Select((block, index) => (block, index))
                .Where(entry => entry.block.Type.Equals(DocumentBlockTypes.Heading, StringComparison.OrdinalIgnoreCase) && entry.block.Level is 1 or 2 && entry.block.LeftCm is null)
                .ToDictionary(entry => entry.index, entry => (entry.block.Level!.Value, (entry.block.Text ?? string.Empty).Trim()));

            // Bands: header text at the top, footer text plus "page X / Y" at the bottom. The body keeps the
            // margins unless a band needs more room.
            var bandFont = resources.GetFont(FontStyle.Regular);
            var bandLineHeight = bandFont.LineHeight(BandFontSize);

            IReadOnlyList<TextLine> Band(string? text) => string.IsNullOrWhiteSpace(text) ? [] : BandLayout(text);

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
            _top = headerLineCount == 0
                ? marginTop
                : Math.Max(marginTop, _headerTop + (headerLineCount * bandLineHeight) + BandGap);

            // An empty pageNumberText leaves the page number out. The page count isn't known yet, so the band
            // reserves the lines of the text with the widest numbers it can show; it may wrap or contain line breaks.
            _pageNumberText = spec.Theme?.PageNumberText ?? DefaultPageNumberText;
            var pageNumberLines = string.IsNullOrWhiteSpace(_pageNumberText)
                ? 0
                : BandLayout(FormatPageNumber(_pageNumberText, WidestPageNumber, WidestPageNumber)).Count;

            _footerBottom = _pageHeight - Math.Min(MaxBandDistance, marginBottom / 2);
            var footerHeight = (_footerTextLineCount + pageNumberLines) * bandLineHeight;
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

        private double ContentHeight => _bottom - _top - (2 * _boxPadding);

        private bool AtPageTop => _cursor <= _contentTop + Tolerance;

        // The bottom of the flow content on the current page: above its notes.
        private double Bottom => _bottom - _notesHeights[^1];

        // The bottom of the block being added: above the padding of its boxed quotes as well.
        private double BlockBottom => Bottom - _boxPadding;

        // Nothing on the page yet, not even the rest of a note: moving to the next page gives no more room.
        private bool PageIsEmpty => AtPageTop && _pageNotes[^1].Count == 0;

        // Nothing on the page but spacers, or nothing at all.
        private bool HasOnlySpacers => _cursor <= Math.Max(_contentTop, _spacersEnd) + Tolerance && _pageNotes[^1].Count == 0;

        /// <summary>Whether content fits below the cursor with its new notes (<see cref="NotesHeight"/>).</summary>
        private bool Fits(double height, double notes = 0) =>
            _cursor + height + notes + (notes > 0 && _pageNotes[^1].Count == 0 ? NotesOverhead : 0) <= BlockBottom + Tolerance;

        // Starts a new page (or more, past pages the rest of a long note fills) when content doesn't fit on this one.
        private void EnsureRoom(double height, double notes = 0)
        {
            while (!PageIsEmpty && !Fits(height, notes))
            {
                NewPage(PageBreakCause.Content);
            }
        }

        /// <summary>The notes for the bottom of the pages, before any block is added.</summary>
        public void SetNotes(IEnumerable<TextBlock> notes)
        {
            foreach (var note in notes)
            {
                _notes[note.Anchor!] = note;
            }
        }

        // The notes the lines refer to that aren't on the page yet, in order.
        private IEnumerable<PageNote> NewNotes(IEnumerable<TextLine> lines)
        {
            if (_notes.Count == 0 || _bandPage is not null)
            {
                return [];
            }

            return lines
                .SelectMany(line => line.Segments)
                .Where(segment => segment is { Superscript: true, Link: ['#', ..] })
                .Select(segment => segment.Link![1..])
                .Distinct(StringComparer.Ordinal)
                .Where(id => _notes.ContainsKey(id) && !_placedNotes.Contains(id))
                .Select(MeasureNote);
        }

        private PageNote MeasureNote(string id)
        {
            if (!_measuredNotes.TryGetValue(id, out var note))
            {
                var block = _notes[id];
                var line = _measuredLine;
                _measuredLine = block.Line;
                var (lines, metrics) = MeasureText(block, FrameOf(block).Width);
                _measuredLine = line;
                note = new PageNote(block, lines, metrics);
                _measuredNotes[id] = note;
            }

            return note;
        }

        /// <summary>
        /// The height of the new notes the lines refer to; 0 while the rest of an earlier note waits for the next page,
        /// since they then follow it there.
        /// </summary>
        private double NotesHeight(IEnumerable<TextLine> lines) =>
            _carriedNotes.Count != 0 ? 0 : NewNotes(lines).Sum(note => note.Lines.Count * note.Metrics.LineHeight);

        /// <summary>
        /// Puts the new notes of placed lines at the bottom of the page, below content that ends at
        /// <paramref name="contentBottom"/>; what doesn't fit goes to the next page.
        /// </summary>
        private void AddNotes(IEnumerable<TextLine> lines, double contentBottom)
        {
            foreach (var note in NewNotes(lines).ToArray())
            {
                // Every copy is a destination of its own, so a reference links to the note on its page.
                var id = note.Block.Anchor!;
                var copy = _noteCopies.TryGetValue(id, out var before) ? before.Count + 1 : 1;
                var anchor = copy == 1 ? id : string.Create(CultureInfo.InvariantCulture, $"{id}.{copy}");
                _noteCopies[id] = (copy, anchor);
                _placedNotes.Add(id);
                AddNotePart(new NotePart(note, 0, note.Lines.Count, anchor), contentBottom + _boxPadding);
            }
        }

        private void AddNotePart(NotePart part, double contentBottom)
        {
            if (_carriedNotes.Count != 0)
            {
                _carriedNotes.Add(part);
                return;
            }

            var lineHeight = part.Note.Metrics.LineHeight;
            var empty = _pageNotes[^1].Count == 0;
            var overhead = empty ? NotesOverhead : 0;
            var room = (int)Math.Floor((Bottom - contentBottom - overhead + Tolerance) / lineHeight);
            if (empty && contentBottom <= _top + _boxPadding + Tolerance && room < 1)
            {
                throw new InvalidOperationException(
                    $"blocks[{part.Note.Block.Index}] footnote has lines {lineHeight / Cm:0.##} cm tall; a line does not fit on a " +
                    $"page ({ContentHeight / Cm:0.##} cm available).");
            }

            var count = Math.Clamp(room, 0, part.Count);
            if (count > 0)
            {
                _pageNotes[^1].Add(part with { Count = count });
                _notesHeights[^1] += overhead + (count * lineHeight);
            }

            if (count < part.Count)
            {
                _carriedNotes.Add(part with { First = part.First + count, Count = part.Count - count });
            }
        }

        /// <summary>
        /// Writes the notes of page index <paramref name="page"/>: the rule, then each note with its number, up to the
        /// bottom of the body. In the structure they are one list after the body.
        /// </summary>
        private void PlaceNotes(int page)
        {
            if (_pageNotes[page].Count == 0)
            {
                return;
            }

            var top = _bottom - _notesHeights[page] + NotesSpaceBefore;
            Begin(Origin.None);
            _node = null;
            Emit(new LineItem(_left, top + (NotesRuleThickness / 2), _left + NotesRuleWidth, top + (NotesRuleThickness / 2), NotesRuleThickness, _text));
            top += NotesRuleThickness + NotesSpaceAfterRule;
            foreach (var (note, first, count, anchor) in _pageNotes[page])
            {
                var block = note.Block;
                var (left, width) = FrameOf(block);
                Begin(new Origin(LayoutBlockKind.Footnote, block.Line > 0 ? block.Line : null, [], null));
                if (first == 0)
                {
                    // Each copy is a list item with its number.
                    foreach (var container in block.Containers)
                    {
                        _placedMarkers.Remove(container);
                        _containerNodes.Remove(container);
                    }

                    note.Node = StructureOf(block);
                }

                _node = note.Node;
                _openLink = null;
                for (var index = first; index < first + count; index++)
                {
                    var line = note.Lines[index];
                    if (index == 0)
                    {
                        _anchors.Add(new LayoutAnchor(anchor, page + 1, left + ShiftOf(page), top));
                    }

                    Extend(left, top, width, note.Metrics.LineHeight);
                    Placed(block, top, top + note.Metrics.LineHeight, top + note.Metrics.Ascent);
                    PlaceLine(line, note.Metrics, block.Style.Face, block.Style.FontSize, left, top, TextColor(block), _accent);
                    if (line.Overflow)
                    {
                        Overflow(new LayoutBox(left, top, width, note.Metrics.LineHeight), line.OverflowPath, "A word is broken because it doesn't fit the line.");
                    }

                    top += note.Metrics.LineHeight;
                }
            }

            _node = null;
        }

        /// <summary>A note broken into lines; its structure element is shared by its parts.</summary>
        private sealed record PageNote(TextBlock Block, IReadOnlyList<TextLine> Lines, LineMetrics Metrics)
        {
            public StructureNode? Node { get; set; }
        }

        /// <summary>Lines of a note on one page; <paramref name="Anchor"/> is the destination of this copy of the note.</summary>
        private readonly record struct NotePart(PageNote Note, int First, int Count, string Anchor);

        /// <summary>Adds <paramref name="block"/>, which is <paramref name="blocks"/>[<paramref name="index"/>].</summary>
        public void Add(LayoutBlock block, IReadOnlyList<LayoutBlock> blocks, int index)
        {
            _measuredLine = block.Line;
            try
            {
                AddBlock(block, blocks, index);
            }
            catch (MissingGlyphException ex) when (ex.Line is null && _measuredLine > 0)
            {
                ex.Line = _measuredLine;
                throw;
            }
        }

        private void AddBlock(LayoutBlock block, IReadOnlyList<LayoutBlock> blocks, int index)
        {
            if (_columns is { } done && index >= done.End)
            {
                EndColumns(done);
            }

            // The figures of a section come before the next one.
            if (index > _floated && block is TextBlock { KeepTogether: true, Position: null, HeadingLevel: var level } && _columns is null)
            {
                while (_floats.Any(figure => figure.Section >= level))
                {
                    NewPage(PageBreakCause.Content);
                }

                _section = level;
            }

            if (index <= _floated || (block is ImageBlock { Floats: true, Position: null } image && FloatsAway(image, blocks, index)))
            {
                return;
            }

            if (block is TextBlock { IndentAfterFloat: > 0 } continued && _floated == index - 1)
            {
                block = continued with { FirstLineIndent = continued.IndentAfterFloat };
            }

            Begin(new Origin(KindOf(block), block.Line > 0 ? block.Line : null, block is ImageBlock imageBlock ? imageBlock.DataPaths : [], null));
            _node = StructureOf(block);
            _openLink = null;
            (_frameLeft, _frameWidth) = FrameOf(block);
            CloseQuoteRules(block);
            _boxPadding = block.Containers.Sum(container => container.Box?.Padding ?? 0);
            if (_columns is { } open)
            {
                StartInColumn(open, blocks, index);
            }
            else if (_rows.TryGetValue(index, out var row))
            {
                StartColumns(row, blocks, index);
            }
            else if (block is TextBlock { PageBreakBefore: { } start, Position: null } chapter)
            {
                StartPage(start);
                _cursor += chapter.PageTopSpace;
            }
            else
            {
                KeepGroupTogether(blocks, index);
                AddSpaceBefore(block);
            }

            switch (block)
            {
                case TextBlock { Position: { } position } text:
                    if (position.Pages != PageRepeat.Following)
                    {
                        AddPositionedText(text, position);
                    }

                    _hasPositioned |= position.Pages == PageRepeat.This;
                    RepeatOnLaterPages(text, position);
                    break;
                case TextBlock { KeepTogether: true } heading:
                    AddFlowText(heading, RoomToStart(blocks, index));
                    if (heading.Bands is { } own)
                    {
                        LeaveOutBands(own);
                    }

                    break;
                case TextBlock text:
                    AddFlowText(text, RoomAfter(blocks, index));
                    break;
                case TableBlock table:
                    AddTable(table, RoomAfter(blocks, index));
                    break;
                case ImageBlock { Position: { } position } positioned:
                    if (position.Pages != PageRepeat.Following)
                    {
                        AddPositionedImage(positioned, position);
                    }

                    _hasPositioned |= position.Pages == PageRepeat.This;
                    RepeatOnLaterPages(positioned, position);
                    break;
                case ImageBlock flow:
                    AddFlowImage(flow, flow.KeepWithCaption && blocks[index + 1] is TextBlock caption ? CaptionHeight(caption) : null, flow.KeepWithNext ? RoomToStart(blocks, index) : null);
                    break;
                case DividerBlock divider:
                    AddDivider(divider, RoomToStart(blocks, index));
                    break;
                case SpacerBlock when AtPageTop && _startedByLayout && _columns is null:
                    break;
                case SpacerBlock spacer:
                    var onlySpacers = HasOnlySpacers;
                    _cursor = Math.Min(Bottom, _cursor + spacer.Height);
                    _spacersEnd = onlySpacers ? _cursor : _spacersEnd;
                    break;
                case PageBreakBlock pageBreak:
                    FinishFloats();
                    NewPage(PageBreakCause.Explicit);
                    TurnTo(pageBreak.Side);
                    break;
                case PageBandsBlock bands:
                    LeaveOutBands(bands);
                    break;
                case EmptyItemBlock empty:
                    AddEmptyItem(empty);
                    break;
                case CodeBlock code:
                    AddCode(code, RoomAfter(blocks, index));
                    break;
                case TocBlock toc:
                    AddToc(toc);
                    break;
                default:
                    throw new InvalidOperationException($"blocks[{block.Index}] has an unsupported block type.");
            }

            // A boxed quote's padding below a last block that has no space after of its own (an image, a table).
            if (block.SpaceAfterQuote > 0)
            {
                _cursor = Math.Min(Bottom, _cursor + block.SpaceAfterQuote);
            }
        }

        // The next page for a heading that starts one, unless nothing is on the current page yet (what repeats on every
        // page doesn't count). Spacers at the top of
        // that page are the heading's: their height stays above it.
        private void StartPage(string side)
        {
            FinishFloats();
            var spacers = 0.0;
            if (HasOnlySpacers && !_hasPositioned)
            {
                spacers = _cursor - _contentTop;
            }
            else
            {
                NewPage(PageBreakCause.Explicit);
            }

            TurnTo(side);
            _cursor = _contentTop + spacers;
        }

        // The bands a :::page directive or a heading leaves out on the current page.
        private void LeaveOutBands(PageBandsBlock bands) => _pageBands[^1] = _pageBands[^1] with
        {
            Header = _pageBands[^1].Header && bands.Header,
            Footer = _pageBands[^1].Footer && bands.Footer,
            PageNumber = _pageBands[^1].PageNumber && bands.PageNumber,
        };

        /// <summary>A floating image and its caption, on their way to the top of a page, with their structure elements.</summary>
        private sealed record FloatingImage(ImageBlock Image, StructureNode? ImageNode, TextBlock? Caption, StructureNode? CaptionNode)
        {
            /// <summary>The level of the section it stays in: headings of that level and above wait for it; 0 for none.</summary>
            public int Section { get; init; }
        }

        // Whether a floating image doesn't fit below the cursor (or follows one that didn't): it goes to the top of the
        // next page, and the blocks after it go on here. One that fits, or starts a page, stays where it is.
        private bool FloatsAway(ImageBlock image, IReadOnlyList<LayoutBlock> blocks, int index)
        {
            var caption = image.KeepWithCaption ? blocks[index + 1] as TextBlock : null;
            CloseQuoteRules(image);
            _boxPadding = 0;
            _frameLeft = _left;
            _frameWidth = _width;
            var (height, lines) = FloatHeight(image, caption);
            var notes = NotesHeight(lines);
            if (!FitsOnAPage(height, notes) || (_floats.Count == 0 && (PageIsEmpty || Fits(SpaceBeforeOf(image) + height, notes))))
            {
                return false;
            }

            // Their elements now, so a tagged PDF reads them where the template has them.
            _floats.Enqueue(new FloatingImage(image, StructureOf(image), caption, caption is null ? null : StructureOf(caption))
            {
                Section = !image.FloatsInSection ? 0 : _section == 0 ? ElementStyles.MaxHeadingLevel : _section
            });
            _floated = caption is null ? index : index + 1;

            // The space below the figure isn't needed between the blocks that are now next to each other.
            while (_floated + 1 < blocks.Count && blocks[_floated + 1] is SpacerBlock)
            {
                _floated++;
            }

            return true;
        }

        private (double Height, IReadOnlyList<TextLine> Lines) FloatHeight(ImageBlock image, TextBlock? caption)
        {
            var height = ResolveFlowImageSize(image, _width).Height;
            return caption is null ? (height, []) : CaptionHeight(caption) is var below ? (height + below.Height, below.Lines) : default;
        }

        // The waiting floating images that fit at the top of the page that just started. The block being added goes on
        // below them, so what it had set comes back afterwards.
        private void PlaceFloats()
        {
            if (_floats.Count == 0 || _placingFloats)
            {
                return;
            }

            _placingFloats = true;
            var (origin, node, frameLeft, frameWidth, boxPadding, line) = (_origin, _node, _frameLeft, _frameWidth, _boxPadding, _measuredLine);
            (_frameLeft, _frameWidth, _boxPadding) = (_left, _width, 0);
            var top = _cursor;
            _contentTop = _top;
            _cursor = _top;
            var placed = false;
            while (_floats.TryPeek(out var next))
            {
                var (height, lines) = FloatHeight(next.Image, next.Caption);
                var before = AtPageTop ? 0 : SpaceBeforeOf(next.Image);
                if (!PageIsEmpty && !Fits(before + height, NotesHeight(lines)))
                {
                    break;
                }

                _floats.Dequeue();
                placed = true;
                BeginBlock(next.Image, next.ImageNode);
                _cursor += before;
                AddFlowImage(next.Image, null, null);
                if (next.Caption is { } caption)
                {
                    BeginBlock(caption, next.CaptionNode);
                    _cursor += caption.SpaceBefore;
                    AddFlowText(caption, null);
                }
            }

            Begin(origin);
            (_node, _frameLeft, _frameWidth, _boxPadding, _measuredLine) = (node, frameLeft, frameWidth, boxPadding, line);
            _openLink = null;
            _contentTop = _top + (placed ? 0 : boxPadding);
            _cursor = placed ? _cursor + boxPadding : top;
            _placingFloats = false;
        }

        // Before a page break in the template, and at the end: the waiting floating images on pages of their own.
        private void FinishFloats()
        {
            while (_floats.Count != 0)
            {
                NewPage(PageBreakCause.Content);
            }
        }

        private void BeginBlock(LayoutBlock block, StructureNode? node)
        {
            Begin(new Origin(KindOf(block), block.Line > 0 ? block.Line : null, block is ImageBlock image ? image.DataPaths : [], null));
            _node = node;
            _openLink = null;
            _measuredLine = block.Line;
        }

        // From an empty page to one on the given side (right: odd): the page in between stays blank, without bands.
        private void TurnTo(string? side)
        {
            if (side is not ("right" or "left") || (_pages.Count % 2 == 1) == (side == "right"))
            {
                return;
            }

            // A page that holds a positioned block isn't blank.
            if (Items.Count == 0)
            {
                _pageBands[^1] = PageBands.None;
            }

            NewPage(PageBreakCause.Explicit);
        }

        // Space before a block: none at the top of a page, where only the padding of its boxed quotes stays; when it
        // doesn't fit, the page ends and the block starts the next.
        private void AddSpaceBefore(LayoutBlock block)
        {
            if (AtPageTop)
            {
                _contentTop = _top + _boxPadding;
                _cursor = _contentTop;
                return;
            }

            var space = SpaceBeforeOf(block);
            if (space <= 0)
            {
                return;
            }

            if (_cursor + space >= BlockBottom - Tolerance)
            {
                NewPage(PageBreakCause.Content);
                return;
            }

            _cursor += space;
        }

        // pages=all|following: the block goes on every page after the current one, placed when the pages are known.
        private void RepeatOnLaterPages(LayoutBlock block, FramePosition position)
        {
            if (position.Pages != PageRepeat.This)
            {
                _repeated.Add(new RepeatedBlock(block, position, _origin, _pages.Count));
            }
        }

        // Positioned blocks don't move the cursor, and a page break starts a page anyway.
        private static double SpaceBeforeOf(LayoutBlock block) =>
            block is PageBreakBlock or PageBandsBlock or TextBlock { Position: not null } or ImageBlock { Position: not null } ? 0 : block.SpaceBefore;

        public LaidOutDocument Finish()
        {
            _boxPadding = 0;
            FinishFloats();
            while (_carriedNotes.Count != 0)
            {
                NewPage(PageBreakCause.Content);
            }

            _boxPadding = 0;
            PlaceTocNumbers();

            while (_quoteRules.Count > 0)
            {
                var rule = _quoteRules[0];
                _quoteRules.RemoveAt(0);
                DrawQuoteRule(rule);
            }

            // The bands and the copies of repeated blocks are page furniture.
            _node = null;
            var bandFont = _resources.GetFont(FontStyle.Regular);
            var bandLineHeight = bandFont.LineHeight(BandFontSize);
            var pageCount = _pages.Count;
            var pages = new List<LaidOutPage>(pageCount);

            for (var index = 0; index < pageCount; index++)
            {
                var items = _pages[index];

                _bandPage = index;
                PlaceNotes(index);
                var bands = _pageBands[index];
                foreach (var repeated in _repeated.Where(repeated => index >= repeated.FirstPage && bands != PageBands.None))
                {
                    Begin(repeated.Origin);
                    switch (repeated.Block)
                    {
                        case TextBlock text:
                            AddPositionedText(text, repeated.Position);
                            break;
                        case ImageBlock image:
                            AddPositionedImage(image, repeated.Position);
                            break;
                    }
                }

                Begin(new Origin(LayoutBlockKind.Header, null, [], null));
                var headerLines = bands.Header
                    ? BandLines(index == 0 ? _firstHeaderText : _headerText, index == 0 ? _firstHeaderLines : _headerLines, index, pageCount, _headerLineCount, bandFont)
                    : [];
                PlaceLines(headerLines, bandFont, FontStyle.Regular, BandFontSize, _left, _headerTop, RgbColor.Gray);

                var pageNumber = string.IsNullOrWhiteSpace(_pageNumberText) || !bands.Footer || !bands.PageNumber
                    ? []
                    : BandLayout(FormatPageNumber(_pageNumberText, index + 1, pageCount));
                var footerText = bands.Footer
                    ? BandLines(index == 0 ? _firstFooterText : _footerText, index == 0 ? _firstFooterTextLines : _footerTextLines, index, pageCount, _footerTextLineCount, bandFont)
                    : [];
                var footerLines = footerText.Concat(pageNumber).ToArray();
                var footerTop = _footerBottom - (footerLines.Length * bandLineHeight);
                Begin(new Origin(LayoutBlockKind.Footer, null, [], null));
                PlaceLines(footerLines, bandFont, FontStyle.Regular, BandFontSize, _left, footerTop, RgbColor.Gray);

                // A part that placed nothing (a table without header over no rows) isn't a block on the page.
                pages.Add(new LaidOutPage(index + 1, items)
                {
                    Blocks = _parts[index].Where(part => part.Placed).Select(part => part.Build()).ToArray()
                });
            }

            _bandPage = null;
            return new LaidOutDocument(_pageWidth, _pageHeight, pages)
            {
                Events = _events.ToArray(),
                Structure = _structure,
                Anchors = _anchors.ToArray(),
            };
        }

        // A destination on the current page; an id placed before keeps its first place.
        private void AddAnchor(string? id, double x, double top)
        {
            if (id is not null && _bandPage is null && _anchorIds.Add(id))
            {
                _anchors.Add(new LayoutAnchor(id, CurrentPage + 1, x + ShiftOf(CurrentPage), top));
            }
        }

        // The first page, without an event.
        private void NewPage()
        {
            _pages.Add([]);
            _parts.Add([]);
            _pageBands.Add(PageBands.All);
            _pageNotes.Add([]);
            _notesHeights.Add(0);
            _contentTop = _top + _boxPadding;
            _cursor = _contentTop;

            // The rest of the notes that didn't fit on the previous page; they count as notes of this page.
            NotePart[] carried = [.. _carriedNotes];
            _carriedNotes.Clear();
            _placedNotes.Clear();
            foreach (var part in carried)
            {
                _placedNotes.Add(part.Note.Block.Anchor!);
                AddNotePart(part, _top);
            }
        }

        private void NewPage(PageBreakCause cause)
        {
            NewPage();
            _startedByLayout = cause != PageBreakCause.Explicit;
            _spacersEnd = 0;
            _hasPositioned = false;
            var page = _pages.Count;
            var reason = cause switch
            {
                PageBreakCause.Explicit => "a page break in the template",
                PageBreakCause.KeepWithNext => "a block kept with the block after it",
                _ => "content that didn't fit"
            };
            AddEvent(new LayoutEvent(
                LayoutEventType.PageBreak,
                page,
                box: null,
                _origin.Line,
                dataPath: null,
                string.Create(CultureInfo.InvariantCulture, $"Page {page} starts after {reason}."))
            {
                Cause = cause
            });
            if (cause != PageBreakCause.Explicit)
            {
                PlaceFloats();
            }
        }

        // The page items go to: the current page, or the page whose bands are placed.
        private int CurrentPage => _bandPage ?? (_pages.Count - 1);

        // Starts placing something new: later items and boxes go to a new part.
        private void Begin(Origin origin)
        {
            _origin = origin;
            _part = null;
        }

        // The part of what is being placed on the current page; null for what the report doesn't list (a spacer).
        private PartBuilder? Part()
        {
            if (_origin.Kind is not { } kind)
            {
                return null;
            }

            var page = CurrentPage;
            if (_part is null || _part.Page != page)
            {
                _part = new PartBuilder(kind, _origin.Line, _origin.DataPaths, _origin.Row, page);
                _parts[page].Add(_part);
            }

            return _part;
        }

        // Places an item on the current page, in the part of what is being placed.
        private void Emit(LaidOutItem item)
        {
            item = Mirrored(item, CurrentPage) with { Line = _origin.Line };
            _pages[CurrentPage].Add(item);
            Part()?.Items.Add(item);

            // Lines and rectangles (borders, fills, rules, dividers) are always page furniture.
            if (_node is not null && item is TextRun or ImageItem or LinkItem)
            {
                _structure.Add(item, _node);
            }
        }

        /// <summary>
        /// The structure element of a block's content: a heading by level, a paragraph, code, a table (its rows and
        /// cells are added as they are placed) or a figure with alternative text, inside the elements of its block
        /// quotes and list items. Null for what has no content (a divider, a spacer) and for a decorative image.
        /// </summary>
        private StructureNode? StructureOf(LayoutBlock block)
        {
            var role = block switch
            {
                TextBlock { KeepTogether: true } heading => StructureNode.Heading(heading.HeadingLevel),
                TextBlock => StructureRole.P,
                CodeBlock => StructureRole.Code,
                TableBlock => StructureRole.Table,
                TocBlock => StructureRole.TOC,
                ImageBlock image when !string.IsNullOrWhiteSpace(image.Alt) => StructureRole.Figure,
                _ => (StructureRole?)null
            };

            if (role is not { } known)
            {
                return null;
            }

            return new StructureNode(known, ContainerParent(block.Containers, block.Containers.Count))
            {
                Alt = block is ImageBlock { Alt: { } alt } ? alt.Trim() : null
            };
        }

        /// <summary>
        /// The element inside the first <paramref name="count"/> containers: the document, a block quote, or the body
        /// of a list item; the elements are created when first needed.
        /// </summary>
        private StructureNode ContainerParent(IReadOnlyList<LayoutContainer> containers, int count)
        {
            var parent = _structure.Root;
            for (var index = 0; index < count; index++)
            {
                if (containers[index].Kind == DocumentContainerKind.Column)
                {
                    continue;
                }

                var node = ContainerNode(containers[index], parent);
                if (containers[index].Kind == DocumentContainerKind.ListItem)
                {
                    if (!_itemBodies.TryGetValue(node, out var body))
                    {
                        body = new StructureNode(StructureRole.LBody, node);
                        _itemBodies[node] = body;
                    }

                    node = body;
                }

                parent = node;
            }

            return parent;
        }

        // A block quote's element, or a list item's (in its list's element, created with the first item).
        private StructureNode ContainerNode(LayoutContainer container, StructureNode parent)
        {
            if (_containerNodes.TryGetValue(container, out var node))
            {
                return node;
            }

            if (container.Kind == DocumentContainerKind.Quote)
            {
                node = new StructureNode(StructureRole.BlockQuote, parent);
            }
            else
            {
                var key = container.List ?? container;
                if (!_listNodes.TryGetValue(key, out var list))
                {
                    list = new StructureNode(StructureRole.L, parent);
                    _listNodes[key] = list;
                }

                node = new StructureNode(StructureRole.LI, list);
            }

            _containerNodes[container] = node;
            return node;
        }

        // Extends the box of the current part.
        private void Extend(double x, double y, double width, double height) => Part()?.Extend(x + ShiftOf(CurrentPage), y, width, height);

        // Facing pages: how far flow content on page index <paramref name="page"/> moves right; positioned content stays.
        private double ShiftOf(int page) => _absolute || page % 2 == 0 ? 0 : _mirrorShift;

        private LaidOutItem Mirrored(LaidOutItem item, int page)
        {
            var shift = ShiftOf(page);
            return shift == 0 ? item : item switch
            {
                TextRun run => run with { X = run.X + shift },
                ImageItem image => image with { X = image.X + shift },
                LinkItem link => link with { X = link.X + shift },
                LineItem line => line with { X1 = line.X1 + shift, X2 = line.X2 + shift },
                RectangleItem rectangle => rectangle with { X = rectangle.X + shift },
                _ => item,
            };
        }

        // An event of the layout report, its box moved as the content it points at.
        private void AddEvent(LayoutEvent layoutEvent)
        {
            var shift = ShiftOf(layoutEvent.Page - 1);
            _events.Add(layoutEvent.Box is { } box && shift != 0 ? layoutEvent with { Box = box with { X = box.X + shift } } : layoutEvent);
        }

        private void Overflow(LayoutBox box, string? dataPath, string message) =>
            AddEvent(new LayoutEvent(LayoutEventType.Overflow, CurrentPage + 1, box, _origin.Line, dataPath, message));

        private static LayoutBlockKind? KindOf(LayoutBlock block) => block switch
        {
            TextBlock { KeepTogether: true } => LayoutBlockKind.Heading,
            TextBlock { PageNote: true } => LayoutBlockKind.Footnote,
            TextBlock { Caption: true } => LayoutBlockKind.Caption,
            TextBlock { Containers: [.., { Kind: DocumentContainerKind.ListItem }] } => LayoutBlockKind.ListItem,
            TextBlock { Containers: [.., { Kind: DocumentContainerKind.Quote }] } => LayoutBlockKind.Quote,
            TextBlock => LayoutBlockKind.Paragraph,
            CodeBlock => LayoutBlockKind.Code,
            TableBlock => LayoutBlockKind.Table,
            ImageBlock => LayoutBlockKind.Image,
            DividerBlock => LayoutBlockKind.Divider,
            EmptyItemBlock => LayoutBlockKind.ListItem,
            TocBlock => LayoutBlockKind.TableOfContents,
            _ => null
        };

        /// <summary>The left edge and width of a flow block inside its lists and quotes.</summary>
        private (double Left, double Width) FrameOf(LayoutBlock block)
        {
            var indent = block.Indent + block.RightIndent;
            if (indent <= 0)
            {
                return (_left, _width);
            }

            if (_width - indent < MinimumContentWidth - Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] is indented {indent / Cm:0.##} cm by its lists, quotes and columns, which leaves less " +
                    $"than {MinimumContentWidth / Cm:0.##} cm of the {_width / Cm:0.##} cm body width for its content.");
            }

            return (_left + block.Indent, _width - indent);
        }

        /// <summary>
        /// Records content of <paramref name="block"/> placed on the current page from <paramref name="top"/> to
        /// <paramref name="bottom"/>: the markers of the list items it starts go on the line at
        /// <paramref name="baseline"/>, and the rules of its block quotes reach over it.
        /// </summary>
        private void Placed(LayoutBlock block, double top, double bottom, double baseline)
        {
            // A chapter or section title for {h1} and {h2}: on the page of its first line.
            if (block is TextBlock { Position: null } && _headingTexts.TryGetValue(block.Index, out var heading) && _placedHeadings.Add(block.Index))
            {
                _headings.Add((CurrentPage, heading.Level, heading.Text));
            }

            var left = _left;
            var right = _left + _width;

            // An outer box reaches around the padding of the boxes inside it.
            var inner = block.Containers.Sum(container => container.Box?.Padding ?? 0);
            for (var level = 0; level < block.Containers.Count; level++)
            {
                var container = block.Containers[level];
                if (container.Kind == DocumentContainerKind.ListItem && container.Marker is { } marker && _placedMarkers.Add(container))
                {
                    var markerSize = container.MarkerFontSize > 0 ? container.MarkerFontSize : BaseFontSize;
                    var runs = TextLayouter.Runs(new StyledText(marker, FontStyle.Regular), _resources, markerSize);
                    var width = runs[^1].Offset + runs[^1].Width;

                    // The marker is the item's label, before its body whatever was placed first.
                    var content = _node;
                    _node = ContainerNode(container, ContainerParent(block.Containers, level)).AddFirst(StructureRole.Lbl);
                    foreach (var (piece, offset, pieceWidth) in runs)
                    {
                        Emit(new TextRun(piece.Text, piece.Style, markerSize, left + container.MarkerColumn - width + offset, baseline, pieceWidth, container.MarkerColor ?? _text));
                    }

                    _node = content;
                }
                else if (container.Kind == DocumentContainerKind.Quote)
                {
                    inner -= container.Box?.Padding ?? 0;
                    var page = _pages.Count - 1;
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
                            ItemIndex = _pages[page].Count,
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
        private void CloseQuoteRules(LayoutBlock block)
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
                _pages[rule.Page].Add(Mirrored(new LineItem(rule.X, rule.Top, rule.X, rule.Bottom, QuoteRuleWidth, _accent), rule.Page));
                return;
            }

            // A boxed quote: under its text (inserted where its first item on the page went), the padding around it.
            var top = Math.Max(_top, rule.Top - box.Padding);
            var bottom = Math.Min(_bottom - _notesHeights[rule.Page], rule.Bottom + box.Padding);
            var color = box.BorderColor ?? _accent;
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

            var page = _pages[rule.Page];
            page.InsertRange(rule.ItemIndex, items.Select(item => Mirrored(item, rule.Page)));

            // The quotes still open on this page put their box later: their items moved along.
            for (var index = 0; index < _quoteRules.Count; index++)
            {
                if (_quoteRules[index] is var open && !ReferenceEquals(open, rule) && open.Page == rule.Page && open.ItemIndex >= rule.ItemIndex)
                {
                    _quoteRules[index] = open with { ItemIndex = open.ItemIndex + items.Count };
                }
            }
        }

        // The baseline of a block's first line when it isn't text (an image, a divider, a table row).
        private double MarkerBaseline(double top) => top + (_resources.GetFont(FontStyle.Regular).Ascent * BaseFontSize);

        private static FontStyle CodeStyle => new(Bold: false, Italic: false, Code: true);

        private RgbColor TextColor(TextBlock block) => block.Color ?? _text;

        private static FontStyle CodeFace(CodeBlock block) => block.Family is null ? CodeStyle : new FontStyle(false, false, Family: block.Family);

        private TextStyle HeaderText(TableBlock table) => table.HeaderStyle ?? new TextStyle(BaseFontSize, Bold: true, Italic: false);

        private TextStyle BodyText(TableBlock table) => table.BodyStyle ?? new TextStyle(BaseFontSize, Bold: false, Italic: false);

        /// <summary>
        /// A code block: its source lines (tabs expanded) broken at the character that no longer fits, never justified.
        /// Each page's part gets the background, drawn before its text, and splits between lines.
        /// </summary>
        private void AddCode(CodeBlock block, Room? following)
        {
            var face = CodeFace(block);
            var font = _resources.GetFont(face);
            var lineHeight = font.LineHeight(block.FontSize);
            var ascent = font.Ascent * block.FontSize;
            if ((2 * CodePadding) + lineHeight > ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] code at {block.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm tall; a " +
                    $"line does not fit on a page ({ContentHeight / Cm:0.##} cm available).");
            }

            var lines = CodeLines(block, _frameWidth);
            var next = 0;
            while (next < lines.Count)
            {
                EnsureRoom((2 * CodePadding) + lineHeight);

                var count = Math.Clamp((int)Math.Floor((BlockBottom - _cursor - (2 * CodePadding) + Tolerance) / lineHeight), 1, lines.Count - next);
                if (next + count == lines.Count && following is { } room && !Fits((2 * CodePadding) + (count * lineHeight) + block.SpaceAfter + room.Height, NotesHeight(room.Lines)))
                {
                    // The next block doesn't start on this page: the last lines go along, if that helps.
                    var moved = lines.Count <= WholeLines ? lines.Count : Math.Min(count, LinesPerPage);
                    if (count >= moved && FitsOnAPage((2 * CodePadding) + (moved * lineHeight) + block.SpaceAfter + room.Height, NotesHeight(room.Lines)))
                    {
                        if (count > moved)
                        {
                            count -= moved;
                        }
                        else if (!PageIsEmpty)
                        {
                            NewPage(PageBreakCause.KeepWithNext);
                            following = null;
                            continue;
                        }
                    }
                }

                var height = (2 * CodePadding) + (count * lineHeight);
                Extend(_frameLeft, _cursor, _frameWidth, height);
                Placed(block, _cursor, _cursor + height, _cursor + CodePadding + ascent);
                Emit(new RectangleItem(_frameLeft, _cursor, _frameWidth, height, CodeBackground, null, 0));
                for (var i = 0; i < count; i++)
                {
                    var (text, width, segments) = lines[next + i];
                    if (text.Length != 0)
                    {
                        var lineTop = _cursor + CodePadding + (i * lineHeight);
                        foreach (var (piece, offset, pieceWidth) in Faced(new StyledText(text, face) { Segments = segments }, block.FontSize, width))
                        {
                            Emit(new TextRun(piece.Text, piece.Style, block.FontSize, _frameLeft + CodePadding + offset, lineTop + ascent, pieceWidth, block.Color ?? _text)
                            {
                                Segments = piece.Segments,
                                LineTop = lineTop,
                                LineHeight = lineHeight
                            });
                        }
                    }
                }

                next += count;
                _cursor += height;
                if (next < lines.Count)
                {
                    NewPage(PageBreakCause.Content);
                }
            }

            _cursor += block.SpaceAfter;
        }

        private List<(string Text, double Width, IReadOnlyList<SourceSegment> Segments)> CodeLines(CodeBlock block, double width)
        {
            var face = CodeFace(block);
            return BreakCodeLines(block.Text, block.Segments, (previous, codePoint) => Advance(face, previous, codePoint, block.FontSize), Math.Max(1, width - (2 * CodePadding)));
        }

        // The lines of a code block with their widths and segments: one per source line (at least one; \r\n, \r and \n
        // all end a line), each broken where the next character no longer fits (a line keeps at least one character).
        private static List<(string Text, double Width, IReadOnlyList<SourceSegment> Segments)> BreakCodeLines(
            string text,
            IReadOnlyList<SourceSegment> segments,
            Func<int?, int, double> advanceOf,
            double width)
        {
            var lines = new List<(string, double, IReadOnlyList<SourceSegment>)>();
            var line = new System.Text.StringBuilder();
            var pieces = new List<(int Length, IReadOnlyList<SourceSegment> Segments)>();

            // A bound value may hold Windows or old Mac line breaks: each starts a line, never a printed character.
            var normalized = text.ReplaceLineEndings("\n");
            if (segments.Count != 0)
            {
                var (rewritten, rewrittenSegments) = SourceSegments.Rewrite(text, segments, static (text, index) => text[index] switch
                {
                    '\r' when index + 1 < text.Length && text[index + 1] == '\n' => string.Empty,
                    '\r' or '\u0085' or '\u2028' or '\u2029' or '\f' => "\n",
                    var c => c.ToString()
                });
                segments = rewritten == normalized ? rewrittenSegments : [];
            }

            var start = 0;
            foreach (var source in normalized.Split('\n'))
            {
                var lineWidth = 0d;
                var column = 0;
                var position = start;
                int? previous = null;
                foreach (var rune in source.EnumerateRunes())
                {
                    var path = segments.Count == 0 ? null : SourceSegments.PathAt(segments, position);
                    position += rune.Utf16SequenceLength;
                    var piece = rune.Value == '\t' ? new string(' ', CodeTabSize - (column % CodeTabSize)) : rune.ToString();
                    foreach (var character in piece.EnumerateRunes())
                    {
                        var advance = advanceOf(previous, character.Value);
                        if (line.Length != 0 && lineWidth + advance > width + Tolerance)
                        {
                            lines.Add((line.ToString(), lineWidth, SourceSegments.Concat(pieces)));
                            line.Clear();
                            pieces.Clear();
                            lineWidth = 0;
                            advance = advanceOf(null, character.Value);
                        }

                        line.Append(character.ToString());
                        pieces.Add((character.Utf16SequenceLength, path is null ? [] : [new SourceSegment(0, character.Utf16SequenceLength, path)]));
                        lineWidth += advance;
                        previous = character.Value;
                        column++;
                    }
                }

                lines.Add((line.ToString(), lineWidth, SourceSegments.Concat(pieces)));
                line.Clear();
                pieces.Clear();
                start += source.Length + 1;
            }

            return lines;
        }

        private void AddEmptyItem(EmptyItemBlock block)
        {
            var lineHeight = _resources.GetFont(FontStyle.Regular).LineHeight(block.FontSize);
            EnsureRoom(lineHeight);
            Extend(_frameLeft, _cursor, _frameWidth, lineHeight);
            Placed(block, _cursor, _cursor + lineHeight, MarkerBaseline(_cursor));
            _cursor += lineHeight + block.SpaceAfter;
        }

        /// <summary>
        /// The room (from the cursor) that the block at <paramref name="index"/> needs to start on a page: two lines of a
        /// paragraph (all of one of up to <see cref="WholeLines"/> lines), a table's header and first row, an image with
        /// its caption, all of a block that is kept together. Headings, dividers, spacers and paragraphs kept with the
        /// next block count in full, so a run of them moves with the block after it; positioned blocks are skipped. Null
        /// when there is no block before a page break or the end.
        /// </summary>
        private Room? RoomToStart(IReadOnlyList<LayoutBlock> blocks, int index)
        {
            // Columns that are on one page have their room.
            if (_columns is not null)
            {
                return null;
            }

            var total = 0d;
            var after = 0d;
            var kept = new List<TextLine>();
            // At the end the blocks counted so far need their room, without the space after the last.
            Room? End() => total > 0 ? new(total - after, kept) : null;
            Room Kept(LayoutBlock last, double height) => new(total + height + Math.Max(0, PaddingOf(last) - _boxPadding), kept);
            for (var i = index; i < blocks.Count; i++)
            {
                var block = blocks[i];
                _measuredLine = block.Line;

                // More than a page: no page has room for all of it.
                if (total > ContentHeight)
                {
                    return new(total, kept);
                }

                // A floating image makes room for the block after it.
                if (block is ImageBlock { Floats: true } floating)
                {
                    i += floating.KeepWithCaption ? 1 : 0;
                    while (i + 1 < blocks.Count && blocks[i + 1] is SpacerBlock)
                    {
                        i++;
                    }

                    continue;
                }

                if (block is TextBlock { Position: not null } or ImageBlock { Position: not null } or PageBandsBlock)
                {
                    continue;
                }

                if (block is PageBreakBlock || (i > index && block is TextBlock { PageBreakBefore: not null }))
                {
                    return End();
                }

                total += i > index ? SpaceBeforeAt(blocks, i) : 0;
                if (GroupEnd(blocks, i) is var end && end > i && GroupHeight(blocks, i, end, kept) is var group && total + group <= ContentHeight + Tolerance)
                {
                    if (!StaysWithNext(blocks, end - 1))
                    {
                        return Kept(blocks[end - 1], group);
                    }

                    after = SpaceAfterAt(blocks, end - 1);
                    total += group + after;
                    i = end - 1;
                    continue;
                }

                var width = FrameOf(block).Width;
                switch (block)
                {
                    case TextBlock { KeepTogether: true } heading:
                        after = heading.SpaceAfter;
                        total += HeightOf(heading, width, kept) + after;
                        continue;
                    case TextBlock paragraph:
                        {
                            var (lines, metrics) = MeasureText(paragraph, Math.Max(1, width - (2 * paragraph.FramePadding)));
                            if (lines.Count > WholeLines)
                            {
                                kept.AddRange(lines.Take(LinesPerPage));
                                return Kept(block, paragraph.FramePadding + (LinesPerPage * metrics.LineHeight));
                            }

                            kept.AddRange(lines);
                            var height = (2 * paragraph.FramePadding) + (lines.Count * metrics.LineHeight);
                            if (!paragraph.KeepWithNext)
                            {
                                return Kept(block, height);
                            }

                            after = paragraph.SpaceAfter;
                            total += height + after;
                            continue;
                        }
                    case TableBlock { KeepWithNext: true, Rows.Count: <= 1 } or CodeBlock { KeepWithNext: true } when WholeBlock(block, width, kept) is { } whole:
                        after = SpaceAfterOf(block);
                        total += whole + after;
                        continue;
                    case TableBlock table:
                        return Kept(block, MeasureTableStart(table, width, kept));
                    case ImageBlock image:
                        {
                            var height = HeightOf(image, width, kept);
                            if (image.KeepWithCaption && blocks[i + 1] is TextBlock caption && CaptionHeight(caption) is var below && height + below.Height <= ContentHeight)
                            {
                                kept.AddRange(below.Lines);
                                height += below.Height;
                                i++;
                            }

                            if (!image.KeepWithNext)
                            {
                                return Kept(block, height);
                            }

                            after = SpaceAfterOf(blocks[i]);
                            total += height + after;
                            continue;
                        }
                    case CodeBlock code:
                        return Kept(block, (2 * CodePadding) + _resources.GetFont(CodeFace(code)).LineHeight(code.FontSize));
                    case EmptyItemBlock:
                        return Kept(block, HeightOf(block, width, kept));
                    case DividerBlock:
                        after = SpaceAfterOf(block);
                        total += HeightOf(block, width, kept) + after;
                        continue;
                    case SpacerBlock spacer:
                        after += spacer.Height;
                        total += spacer.Height;
                        continue;
                    default:
                        return null;
                }
            }

            return End();
        }

        // The height of a table or code block too short to split; null for a longer one.
        private double? WholeBlock(LayoutBlock block, double width, List<TextLine> kept) =>
            block is CodeBlock code && CodeLines(code, width).Count > WholeLines ? null : HeightOf(block, width, kept);

        /// <summary>
        /// The room the block after <paramref name="index"/> needs to start, with the space before it, when the block at
        /// <paramref name="index"/> stays with it; else null.
        /// </summary>
        private Room? RoomAfter(IReadOnlyList<LayoutBlock> blocks, int index)
        {
            if (!blocks[index].KeepWithNext || index + 1 >= blocks.Count || RoomToStart(blocks, index + 1) is not { } room)
            {
                return null;
            }

            _measuredLine = blocks[index].Line;
            return room with { Height = SpaceBeforeAt(blocks, index + 1) + room.Height };
        }

        // A caption stays with the next block when its image does.
        private static bool StaysWithNext(IReadOnlyList<LayoutBlock> blocks, int index) =>
            blocks[index].KeepWithNext || (index > 0 && blocks[index - 1] is ImageBlock { KeepWithCaption: true, KeepWithNext: true });

        /// <summary>Room blocks need below the cursor: a height, and the lines in it, whose notes need room too.</summary>
        private readonly record struct Room(double Height, IReadOnlyList<TextLine> Lines);

        // The padding of the boxed quotes around a block; not of those in its column, which count in the column's height.
        private static double PaddingOf(LayoutBlock block) =>
            block.Containers.TakeWhile(container => container.Kind != DocumentContainerKind.Column).Sum(container => container.Box?.Padding ?? 0);

        // Whether room fits on an empty page with its notes: only then moving to the next page helps.
        private bool FitsOnAPage(double height, double notes) =>
            height + notes + (notes > 0 ? NotesOverhead : 0) <= ContentHeight + Tolerance;

        // The end (exclusive) of the blocks kept together that start at index: those of the outermost quote or list
        // item with keepTogether that starts there, or the block itself; index when there are none.
        private int GroupEnd(IReadOnlyList<LayoutBlock> blocks, int index)
        {
            // A :::group and a quote or item may start together: the one that reaches furthest.
            var whole = index;
            var before = index > 0 ? blocks[index - 1].Groups : [];
            if (blocks[index].Groups.FirstOrDefault(group => !before.Contains(group)) is { } directive)
            {
                whole = index + 1;
                while (whole < blocks.Count && blocks[whole].Groups.Contains(directive))
                {
                    whole++;
                }
            }

            // Columns stay together, next to each other.
            if (_rows.TryGetValue(index, out var row))
            {
                whole = Math.Max(whole, row.End);
            }

            var path = blocks[index].Containers;
            var previous = index > 0 ? blocks[index - 1].Containers : [];
            if (path.FirstOrDefault(container => container.KeepWhole && !previous.Contains(container)) is not { } group)
            {
                return Math.Max(whole, blocks[index].KeepWhole ? index + 1 : index);
            }

            var end = index + 1;
            while (end < blocks.Count && blocks[end].Containers.Contains(group))
            {
                end++;
            }

            return Math.Max(whole, end);
        }

        // The height of blocks index to end, without the space before the first and after the last. Adds their lines to kept.
        private double GroupHeight(IReadOnlyList<LayoutBlock> blocks, int index, int end, List<TextLine> kept)
        {
            var total = 0d;
            var after = 0d;
            for (var i = index; i < end; i++)
            {
                if (blocks[i] is TextBlock { Position: not null } or ImageBlock { Position: not null })
                {
                    continue;
                }

                _measuredLine = blocks[i].Line;
                total += after + (i > index ? SpaceBeforeAt(blocks, i) : 0);
                if (_rows.TryGetValue(i, out var row) && row.End <= end)
                {
                    total += Measure(row, blocks).Height;
                    kept.AddRange(row.Lines);
                    i = row.End - 1;
                }
                else
                {
                    total += HeightOf(blocks[i], FrameOf(blocks[i]).Width, kept);
                }

                after = SpaceAfterAt(blocks, i);
            }

            return total;
        }

        // Starts a new page when the blocks kept together from index on don't fit on this one but do on an empty one.
        private void KeepGroupTogether(IReadOnlyList<LayoutBlock> blocks, int index)
        {
            var end = PageIsEmpty || blocks[index] is TextBlock { Position: not null } ? index : GroupEnd(blocks, index);
            if (end == index)
            {
                return;
            }

            var lines = new List<TextLine>();
            var height = GroupHeight(blocks, index, end, lines);
            if (StaysWithNext(blocks, end - 1) && end < blocks.Count && RoomToStart(blocks, end) is { } next)
            {
                // With the start of the block after the group, when a page has room for both.
                var together = height + SpaceAfterAt(blocks, end - 1) + SpaceBeforeAt(blocks, end) + next.Height;
                if (FitsOnAPage(together, NotesHeight(lines.Concat(next.Lines))))
                {
                    height = together;
                    lines.AddRange(next.Lines);
                }
            }

            _measuredLine = blocks[index].Line;
            if (FitsOnAPage(height, NotesHeight(lines)) && !Fits(SpaceBeforeAt(blocks, index) + height, NotesHeight(lines)))
            {
                NewPage(PageBreakCause.Content);
                EnsureRoom(height, NotesHeight(lines));
            }
        }

        /// <summary>A row of columns: the blocks from <see cref="Start"/> to <see cref="End"/> (exclusive), column by column.</summary>
        private sealed class ColumnsRow(int start, int end, string alignment, IReadOnlyList<(int Start, int End)> parts, double spaceBefore, double spaceAfter)
        {
            public int Start { get; } = start;

            public int End { get; } = end;

            public string Alignment { get; } = alignment;

            /// <summary>The columns that have blocks.</summary>
            public IReadOnlyList<(int Start, int End)> Parts { get; } = parts;

            /// <summary>The largest space before a column's first block; the columns start below it.</summary>
            public double SpaceBefore { get; } = spaceBefore;

            /// <summary>The largest space after a column's last block, below the highest column.</summary>
            public double SpaceAfter { get; } = spaceAfter;

            /// <summary>The height of each column, once measured.</summary>
            public double[] Heights { get; } = new double[parts.Count];

            public double? MeasuredHeight { get; set; }

            public double Height => MeasuredHeight ?? 0;

            public List<TextLine> Lines { get; } = [];

            /// <summary>Where the row starts on its page.</summary>
            public double Top { get; set; }
        }

        private static LayoutContainer? ColumnOf(LayoutBlock block) =>
            block.Containers.FirstOrDefault(container => container.Kind == DocumentContainerKind.Column);

        // The padding of the boxed quotes inside a block's column: at its top and bottom, part of the column's height.
        private static double PaddingInColumn(LayoutBlock block) =>
            block.Containers.SkipWhile(container => container.Kind != DocumentContainerKind.Column).Sum(container => container.Box?.Padding ?? 0);

        /// <summary>Finds the rows of columns and gives every column its place in the text width, before any block is added.</summary>
        public void SetColumns(IReadOnlyList<LayoutBlock> blocks)
        {
            for (var start = 0; start < blocks.Count;)
            {
                if (ColumnOf(blocks[start])?.Column?.Columns is not { } row)
                {
                    start++;
                    continue;
                }

                var parts = new List<(int Start, int End)>();
                var end = start;
                while (end < blocks.Count && ColumnOf(blocks[end]) is { } column && ReferenceEquals(column.Column!.Columns, row))
                {
                    var first = end;
                    while (end < blocks.Count && ReferenceEquals(ColumnOf(blocks[end]), column))
                    {
                        end++;
                    }

                    parts.Add((first, end));
                    PlaceColumn(column, row, start);
                }

                var columns = new ColumnsRow(
                    start,
                    end,
                    row.Alignment,
                    parts,
                    parts.Max(part => SpaceBeforeOf(blocks[part.Start]) - PaddingInColumn(blocks[part.Start])),
                    parts.Max(part => SpaceAfterOf(blocks[part.End - 1]) - PaddingInColumn(blocks[part.End - 1])));
                _rows[start] = columns;
                _rowEnds[end - 1] = columns;
                start = end;
            }
        }

        private void PlaceColumn(LayoutContainer column, DocumentColumnsSpec row, int index)
        {
            var set = row.Columns.Sum(other => other.WidthCm ?? 0) * Cm;
            var gaps = (row.Columns.Count - 1) * row.GapCm * Cm;
            var shares = row.Columns.Count(other => other.WidthCm is null);
            if (set + gaps + (shares * MinimumContentWidth) > _width + Tolerance)
            {
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"blocks[{index}] is in {row.Columns.Count} columns that don't fit next to each other: ") +
                    string.Create(CultureInfo.InvariantCulture, $"their widths and gaps take {(set + gaps) / Cm:0.##} cm of the {_width / Cm:0.##} cm body width") +
                    (shares > 0 ? string.Create(CultureInfo.InvariantCulture, $", and a column needs at least {MinimumContentWidth / Cm:0.##} cm.") : "."));
            }

            var share = shares == 0 ? 0 : (_width - set - gaps) / shares;
            var left = 0d;
            foreach (var other in row.Columns)
            {
                var width = other.WidthCm * Cm ?? share;
                if (ReferenceEquals(other, column.Column))
                {
                    column.Indent = left;
                    column.RightIndent = Math.Max(0, _width - left - width);
                    return;
                }

                left += width + (row.GapCm * Cm);
            }
        }

        private double SpaceBeforeAt(IReadOnlyList<LayoutBlock> blocks, int index) =>
            _rows.TryGetValue(index, out var row) ? row.SpaceBefore : SpaceBeforeOf(blocks[index]);

        private double SpaceAfterAt(IReadOnlyList<LayoutBlock> blocks, int index) =>
            _rowEnds.TryGetValue(index, out var row) ? row.SpaceAfter : SpaceAfterOf(blocks[index]);

        private ColumnsRow Measure(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks)
        {
            if (row.MeasuredHeight is not null)
            {
                return row;
            }

            for (var column = 0; column < row.Parts.Count; column++)
            {
                var (start, end) = row.Parts[column];
                var height = PaddingInColumn(blocks[start]) + PaddingInColumn(blocks[end - 1]);
                for (var i = start; i < end; i++)
                {
                    if (blocks[i] is TextBlock { Position: not null } or ImageBlock { Position: not null })
                    {
                        continue;
                    }

                    _measuredLine = blocks[i].Line;
                    height += (i > start ? SpaceBeforeOf(blocks[i]) : 0) + HeightOf(blocks[i], FrameOf(blocks[i]).Width, row.Lines) + (i < end - 1 ? SpaceAfterOf(blocks[i]) : 0);
                }

                row.Heights[column] = height;
            }

            row.MeasuredHeight = row.Heights.Max();
            return row;
        }

        // Starts a row of columns on a page that has room for all of it. One taller than a page isn't a row: its columns
        // follow each other, each in its own width.
        private void StartColumns(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks, int index)
        {
            var padding = _boxPadding;
            _boxPadding = PaddingOf(blocks[index]);
            Measure(row, blocks);
            var notes = NotesHeight(row.Lines);
            KeepGroupTogether(blocks, index);
            _measuredLine = blocks[index].Line;
            if (!FitsOnAPage(row.Height, notes))
            {
                _boxPadding = padding;
                AddSpaceBefore(blocks[index]);
                Overflow(
                    new LayoutBox(_left, _cursor, _width, Math.Max(0, Bottom - _cursor)),
                    null,
                    "The columns don't fit on a page next to each other, so they follow each other.");
                return;
            }

            if (!AtPageTop && Fits(row.SpaceBefore + row.Height, notes))
            {
                _cursor += row.SpaceBefore;
            }
            else if (!PageIsEmpty)
            {
                NewPage(PageBreakCause.Content);
                EnsureRoom(row.Height, notes);
            }

            if (AtPageTop)
            {
                _contentTop = _top + _boxPadding;
                _cursor = _contentTop;
            }

            _boxPadding = padding;
            row.Top = _cursor;
            _columns = row;
            StartInColumn(row, blocks, index);
        }

        // Before a block of the row: a column's first goes to the top of the column, another below the one before it.
        private void StartInColumn(ColumnsRow row, IReadOnlyList<LayoutBlock> blocks, int index)
        {
            for (var column = 0; column < row.Parts.Count; column++)
            {
                if (row.Parts[column].Start == index)
                {
                    var room = row.Height - row.Heights[column];
                    _cursor = row.Top + PaddingInColumn(blocks[index]) + (row.Alignment switch
                    {
                        "middle" => room / 2,
                        "bottom" => room,
                        _ => 0,
                    });
                    return;
                }
            }

            _cursor += SpaceBeforeOf(blocks[index]);
        }

        private void EndColumns(ColumnsRow row)
        {
            _columns = null;
            _cursor = Math.Min(Bottom, row.Top + row.Height + row.SpaceAfter);
        }

        // The height of a flow block without the space around it. Adds its lines to kept.
        private double HeightOf(LayoutBlock block, double width, List<TextLine> kept)
        {
            switch (block)
            {
                case TextBlock text:
                    {
                        var (lines, metrics) = MeasureText(text, Math.Max(1, width - (2 * text.FramePadding)));
                        kept.AddRange(lines);
                        return (2 * text.FramePadding) + (lines.Count * metrics.LineHeight);
                    }
                case TableBlock table:
                    {
                        var height = 0d;
                        var widths = ResolveColumnWidths(table.Columns, width);
                        IEnumerable<RowLayout> rows = table.Rows.Select(row => LayoutRow(row, table.Columns, widths, BodyText(table), BodyRowVerticalPadding));
                        if (table.HeaderRow)
                        {
                            rows = rows.Prepend(LayoutRow([.. table.Columns.Select(column => column.Header)], table.Columns, widths, HeaderText(table), HeaderRowVerticalPadding));
                        }

                        foreach (var row in rows)
                        {
                            kept.AddRange(row.Lines);
                            height += row.Height;
                        }

                        return height;
                    }
                case ImageBlock image:
                    return ResolveFlowImageSize(image, width).Height;
                case CodeBlock code:
                    return (2 * CodePadding) + (CodeLines(code, width).Count * _resources.GetFont(CodeFace(code)).LineHeight(code.FontSize));
                case EmptyItemBlock empty:
                    return _resources.GetFont(FontStyle.Regular).LineHeight(empty.FontSize);
                case DividerBlock { Ornament: { } ornament }:
                    return HeightOf(ornament, width, kept);
                case DividerBlock divider:
                    return divider.Thickness;
                case SpacerBlock spacer:
                    return spacer.Height;
                default:
                    return 0;
            }
        }

        private static double SpaceAfterOf(LayoutBlock block) => block.SpaceAfterQuote + block switch
        {
            TextBlock text => text.SpaceAfter,
            CodeBlock code => code.SpaceAfter,
            EmptyItemBlock empty => empty.SpaceAfter,
            TableBlock => TableSpaceAfter,
            ImageBlock image => image.KeepWithCaption ? ImageSpaceAfter : image.SpaceAfter,
            DividerBlock divider => divider.SpaceAfter,
            _ => 0
        };

        // The fallback lookup for TextLayouter: null without fallback fonts, so text is never split.
        private Func<FontStyle, int, FontStyle?>? Fallbacks => _resources.HasFallbacks ? _resources.Fallback : null;

        // A header, footer or page number text: centred in the body font, at the band size.
        private IReadOnlyList<TextLine> BandLayout(string text) =>
            TextLayouter.Layout([new StyledText(text, FontStyle.Regular)], _resources.GetFont, BandFontSize, _width, TextAlignment.Center, fallback: Fallbacks);

        // A text in one face as runs by face; a text its face writes keeps its width as measured by the caller.
        private IReadOnlyList<(StyledText Piece, double Offset, double Width)> Faced(StyledText text, double fontSize, double width)
        {
            var runs = TextLayouter.Runs(text, _resources, fontSize);
            return runs.Count == 1 && runs[0].Piece == text ? [(text, 0, width)] : runs;
        }

        // The advance of one character in the face it is set in (its own, or a fallback's), in points, kerned with the
        // character before it (null at the start of a line) when that one is in the same face.
        private double Advance(FontStyle face, int? previous, int codePoint, double fontSize)
        {
            var font = FaceOf(codePoint);
            var kerning = previous is { } left && ReferenceEquals(FaceOf(left), font) ? font.GetKerning(left, codePoint) : 0;
            return (font.GetAdvanceWidth(codePoint) + kerning) * fontSize;

            IFontMetrics FaceOf(int character)
            {
                var own = _resources.GetFont(face);
                return !own.CanRender(character) && !TextLayouter.IsInvisible(character) && Fallbacks is { } fallback && fallback(face, character) is { } other
                    ? _resources.GetFont(other)
                    : own;
            }
        }

        private Hyphenator? HyphenatorOf(TextBlock block) =>
            HyphenationLanguages.For(block.Hyphenate, block.HeadingLevel > 0, _hyphenate, _culture);

        private (IReadOnlyList<TextLine> Lines, LineMetrics Metrics) MeasureText(TextBlock block, double width)
        {
            var lines = TextLayouter.Layout(block.Spans, _resources.GetFont, block.Style.FontSize, width, block.Alignment, block.FirstLineIndent, Fallbacks, HyphenatorOf(block));
            return (lines, LineMetrics.Of(block, _resources));
        }

        // A table's header row (when shown) and first row: what has to fit before the table starts on a page. Adds
        // their lines to kept.
        private double MeasureTableStart(TableBlock table, double width, List<TextLine> kept)
        {
            double Start(RowLayout row)
            {
                kept.AddRange(row.Lines);
                return row.Height;
            }

            var widths = ResolveColumnWidths(table.Columns, width);
            var header = table.HeaderRow
                ? Start(LayoutRow(
                    table.Columns.Select(column => column.Header).ToArray(),
                    table.Columns,
                    widths,
                    HeaderText(table),
                    HeaderRowVerticalPadding))
                : 0;
            var firstRow = table.Rows.Count != 0
                ? Start(LayoutRow(table.Rows[0], table.Columns, widths, BodyText(table), BodyRowVerticalPadding))
                : 0;
            return header + firstRow;
        }

        private void AddFlowText(TextBlock block, Room? next)
        {
            var padding = block.FramePadding;
            var (lines, metrics) = MeasureText(block, Math.Max(1, _frameWidth - (2 * padding)));
            var lineHeight = metrics.LineHeight;

            if (lines.Count != 0 && lineHeight + (2 * padding) > ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] text at {block.Style.FontSize:0.##} pt has lines {lineHeight / Cm:0.##} cm " +
                    $"tall; a line does not fit on a page ({ContentHeight / Cm:0.##} cm available).");
            }

            // Headings move to the next page as a whole, and with the first line of the next block when that fits on
            // an empty page (otherwise moving wouldn't help); paragraphs split between lines.
            if (block.KeepTogether)
            {
                var alone = (Height: (lines.Count * lineHeight) + (2 * padding), Notes: NotesHeight(lines));
                var needed = next is { } room && FitsOnAPage(room.Height, NotesHeight(room.Lines))
                    ? (room.Height, NotesHeight(room.Lines))
                    : alone;
                while (!PageIsEmpty && !Fits(needed.Item1, needed.Item2))
                {
                    NewPage(Fits(alone.Height, alone.Notes) ? PageBreakCause.KeepWithNext : PageBreakCause.Content);
                }
            }

            // Part by part: the lines that go on the current page, then the rest on the next. A framed paragraph's part is
            // padded and, with a border, framed on its page.
            var placed = 0;
            var partTop = _cursor;
            while (placed < lines.Count)
            {
                var partOnEmptyPage = PageIsEmpty;
                partTop = _cursor;
                _cursor += padding;
                var count = LinesForPage(block, lines, placed, lineHeight, partOnEmptyPage, block.KeepTogether ? null : next);
                for (var index = placed; index < placed + count; index++)
                {
                    var line = lines[index];
                    AddNotes([line], _cursor + lineHeight + padding);
                    var box = new LayoutBox(_frameLeft + padding, _cursor, Math.Max(1, _frameWidth - (2 * padding)), lineHeight);
                    AddAnchor(block.Anchor, box.X, box.Y);
                    Extend(box.X, box.Y, box.Width, box.Height);
                    Placed(block, _cursor, _cursor + lineHeight, _cursor + metrics.Ascent);
                    PlaceLine(line, metrics, block.Style.Face, block.Style.FontSize, _frameLeft + padding, _cursor, TextColor(block), _accent);
                    if (line.Overflow)
                    {
                        Overflow(box, line.OverflowPath, "A word is broken because it doesn't fit the line.");
                    }

                    // A line alone on its page, which only a page without room for two lines leaves.
                    if (!block.KeepTogether && count == 1 && lines.Count > 1 && (index == 0 || index == lines.Count - 1))
                    {
                        AddEvent(new LayoutEvent(
                            index == 0 ? LayoutEventType.Orphan : LayoutEventType.Widow,
                            CurrentPage + 1,
                            box,
                            _origin.Line,
                            FirstPath([line]),
                            index == 0
                                ? "The first line of a paragraph is alone at the bottom of the page."
                                : "The last line of a paragraph is alone at the top of the page."));
                    }

                    _cursor += lineHeight;
                }

                placed += count;
                if (placed < lines.Count)
                {
                    if (count > 0)
                    {
                        CloseFlowFramePart(block, partTop, padding);
                    }

                    NewPage(PageBreakCause.Content);
                }
            }

            CloseFlowFramePart(block, partTop, padding);
            _cursor += block.SpaceAfter;
        }

        /// <summary>
        /// How many of a paragraph's lines from <paramref name="start"/> on go on the current page: those that fit with
        /// their notes, but at least <see cref="LinesPerPage"/> on this page and on the next, and none when the paragraph is
        /// kept whole, or has to move along with the start of the next block (<paramref name="next"/>). Zero moves on to the
        /// next page; an empty page takes at least one line.
        /// </summary>
        private int LinesForPage(TextBlock block, IReadOnlyList<TextLine> lines, int start, double lineHeight, bool pageIsEmpty, Room? next)
        {
            var padding = block.FramePadding;
            var rest = lines.Count - start;
            var fitting = 0;
            while (fitting < rest && Fits(((fitting + 1) * lineHeight) + padding, NotesHeight(lines.Skip(start).Take(fitting + 1))))
            {
                fitting++;
            }

            if (block.KeepTogether)
            {
                return pageIsEmpty ? Math.Max(1, fitting) : fitting;
            }

            var isShort = lines.Count <= WholeLines;
            int count;
            if (fitting == rest)
            {
                if (next is not { } room || HasRoomFor(room))
                {
                    return rest;
                }

                // The next block doesn't start on this page: the last lines go along, if that helps.
                var moved = isShort || block.KeepWhole ? lines.Count : LinesPerPage;
                var tail = lines.Skip(lines.Count - moved).Concat(room.Lines).ToArray();
                var height = (moved * lineHeight) + (2 * padding) + block.SpaceAfter + room.Height;
                count = rest - moved;
                if ((pageIsEmpty && count < LinesPerPage) || count < 0 || !FitsOnAPage(height, NotesHeight(tail)))
                {
                    return rest;
                }
            }
            else
            {
                count = Math.Max(0, Math.Min(fitting, rest - LinesPerPage));
                if (start == 0 && (isShort || block.KeepWhole) && FitsOnAPage((rest * lineHeight) + (2 * padding), NotesHeight(lines)))
                {
                    count = 0;
                }
            }

            if (start == 0 && count < LinesPerPage)
            {
                count = 0;
            }

            return count == 0 && pageIsEmpty ? Math.Max(1, fitting < rest ? Math.Max(fitting - 1, 1) : rest) : count;

            bool HasRoomFor(Room below) => Fits(
                (rest * lineHeight) + padding + block.SpaceAfter + below.Height,
                NotesHeight(lines.Skip(start).Concat(below.Lines)));
        }

        /// <summary>
        /// A table of contents: per entry its title, indented by level below the shallowest, wrapped left of a column
        /// for the page number (as wide as the widest number), an entry kept on one page. The numbers are placed by
        /// <see cref="PlaceTocNumbers"/>, so the layout needs one pass.
        /// </summary>
        private void AddToc(TocBlock toc)
        {
            if (toc.Entries.Count == 0)
            {
                return;
            }

            var face = toc.Style.Face;
            var font = _resources.GetFont(face);
            var fontSize = toc.Style.FontSize;
            var metrics = LineMetrics.Of([face], fontSize, _resources).At(toc.LineHeight, fontSize);
            var numberColumn = font.MeasureWidth(WidestPageNumber.ToString(CultureInfo.InvariantCulture), fontSize) + TocNumberGap;
            var shallowest = toc.Entries.Min(entry => entry.Level);
            var color = toc.Color ?? _text;
            var tocNode = _node;
            foreach (var entry in toc.Entries)
            {
                var indent = (entry.Level - shallowest) * TocIndent;
                var width = Math.Max(MinimumContentWidth, _frameWidth - indent - numberColumn);
                var lines = TextLayouter.Layout([new StyledText(entry.Text, face, "#" + entry.Id)], _resources.GetFont, fontSize, width, TextAlignment.Left, fallback: Fallbacks);
                var height = lines.Count * metrics.LineHeight;
                EnsureRoom(height);

                _node = tocNode is null ? null : new StructureNode(StructureRole.TOCI, tocNode);
                var lineTop = _cursor;
                foreach (var line in lines)
                {
                    lineTop = _cursor;
                    Extend(_frameLeft + indent, _cursor, width, metrics.LineHeight);
                    Placed(toc, _cursor, _cursor + metrics.LineHeight, _cursor + metrics.Ascent);
                    PlaceLine(line, metrics, face, fontSize, _frameLeft + indent, _cursor, color, color);
                    _cursor += metrics.LineHeight;
                }

                var part = Part();
                _tocNumbers.Add(new TocNumber(CurrentPage, entry.Id, _frameLeft + _frameWidth, lineTop, metrics, face, fontSize, color, _node, _origin, part, part?.Items.Count ?? 0));
                _cursor += TocEntrySpace;
            }

            _node = tocNode;
            _cursor += toc.SpaceAfter;
        }

        // Each table of contents entry's page number, right-aligned on its last line and linked to its heading.
        private void PlaceTocNumbers()
        {
            var pages = _anchors.ToDictionary(anchor => anchor.Id, anchor => anchor.Page, StringComparer.Ordinal);
            var inserted = new Dictionary<PartBuilder, int>();
            foreach (var number in _tocNumbers)
            {
                if (!pages.TryGetValue(number.Id, out var page))
                {
                    continue;
                }

                var text = page.ToString(CultureInfo.InvariantCulture);
                var width = _resources.GetFont(number.Face).MeasureWidth(text, number.FontSize);
                var x = number.Right - width;
                _bandPage = number.Page;
                // A link is a Link element (PDF/UA-1 7.18.5), here in the entry's TOCI.
                _node = number.Node is null ? null : new StructureNode(StructureRole.Link, number.Node);
                Begin(number.Origin);
                if (number.Part is { } part)
                {
                    // The number belongs to its entry's part of the report, after the entry's text.
                    _part = part;
                    inserted.TryGetValue(part, out var before);
                    part.Extend(x + ShiftOf(CurrentPage), number.Top, width, number.Metrics.LineHeight);
                    var at = number.ItemIndex + before;
                    var count = part.Items.Count;
                    Emit(new TextRun(text, number.Face, number.FontSize, x, number.Top + number.Metrics.Ascent, width, number.Color)
                    {
                        LineTop = number.Top,
                        LineHeight = number.Metrics.LineHeight,
                    });
                    Emit(new LinkItem("#" + number.Id, x, number.Top, width, number.Metrics.LineHeight));
                    var added = part.Items.GetRange(count, part.Items.Count - count);
                    part.Items.RemoveRange(count, added.Count);
                    part.Items.InsertRange(at, added);
                    inserted[part] = before + added.Count;
                }
                else
                {
                    Emit(new TextRun(text, number.Face, number.FontSize, x, number.Top + number.Metrics.Ascent, width, number.Color)
                    {
                        LineTop = number.Top,
                        LineHeight = number.Metrics.LineHeight,
                    });
                    Emit(new LinkItem("#" + number.Id, x, number.Top, width, number.Metrics.LineHeight));
                }
            }

            _bandPage = null;
            _node = null;
        }

        private sealed record TocNumber(
            int Page,
            string Id,
            double Right,
            double Top,
            LineMetrics Metrics,
            FontStyle Face,
            double FontSize,
            RgbColor Color,
            StructureNode? Node,
            Origin Origin,
            PartBuilder? Part,
            int ItemIndex);

        /// <summary>Ends the current page's part of a framed paragraph: its bottom padding, then its border.</summary>
        private void CloseFlowFramePart(TextBlock block, double partTop, double padding)
        {
            if (block.Frame is null)
            {
                return;
            }

            _cursor += padding;
            Extend(_frameLeft, partTop, _frameWidth, _cursor - partTop);
            if (block.Frame.Border)
            {
                Emit(new RectangleItem(_frameLeft, partTop, _frameWidth, _cursor - partTop, null, RgbColor.Black, FrameBorderWidth));
            }
        }

        // Positioned content is placed in page coordinates: facing pages don't move it.
        private void AddPositionedText(TextBlock block, FramePosition position)
        {
            _absolute = true;
            try
            {
                AddPositionedTextAt(block, position);
            }
            finally
            {
                _absolute = false;
            }
        }

        private void AddPositionedImage(ImageBlock block, FramePosition position)
        {
            _absolute = true;
            try
            {
                AddPositionedImageAt(block, position);
            }
            finally
            {
                _absolute = false;
            }
        }

        private void AddPositionedTextAt(TextBlock block, FramePosition position)
        {
            var frameWidth = position.Width ?? Math.Max(Cm, _pageWidth - position.Left - _marginRight);
            var textWidth = Math.Max(1, frameWidth - (2 * position.Padding));
            var (lines, metrics) = MeasureText(block, textWidth);
            var textHeight = lines.Count * metrics.LineHeight;
            var frame = new LayoutBox(position.Left, position.Top, frameWidth, position.Height ?? (textHeight + (2 * position.Padding)));
            Extend(frame.X, frame.Y, frame.Width, frame.Height);
            if (position.Height is { } declared && textHeight + (2 * position.Padding) > declared + Tolerance)
            {
                Overflow(frame, FirstPath(lines), "The text is taller than its frame.");
            }

            if (frame.X + frame.Width > _pageWidth + Tolerance || frame.Y + frame.Height > _pageHeight + Tolerance)
            {
                Overflow(frame, FirstPath(lines), "The frame reaches past the edge of the page.");
            }

            if (position.Border)
            {
                var frameHeight = position.Height ?? (textHeight + (2 * position.Padding));
                Emit(new RectangleItem(
                    position.Left,
                    position.Top,
                    frameWidth,
                    frameHeight,
                    null,
                    RgbColor.Black,
                    FrameBorderWidth));
            }

            AddNotes(lines, _cursor);
            for (var i = 0; i < lines.Count; i++)
            {
                var top = position.Top + position.Padding + (i * metrics.LineHeight);
                PlaceLine(
                    lines[i],
                    metrics,
                    block.Style.Face,
                    block.Style.FontSize,
                    position.Left + position.Padding,
                    top,
                    TextColor(block),
                    _accent);
                if (lines[i].Overflow)
                {
                    Overflow(
                        new LayoutBox(position.Left + position.Padding, top, textWidth, metrics.LineHeight),
                        lines[i].OverflowPath,
                        "A word is broken because it doesn't fit the line.");
                }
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

        // The room an image's caption needs below the image: the gap and the caption's lines.
        private Room CaptionHeight(TextBlock caption)
        {
            var (lines, metrics) = MeasureText(caption, FrameOf(caption).Width);
            return new Room(ImageSpaceAfter + caption.SpaceBefore + (lines.Count * metrics.LineHeight), lines);
        }

        // A flow image; <paramref name="caption"/> is the room its caption needs on the same page, and
        // <paramref name="next"/> the room for all of it with the start of the block after it.
        private void AddFlowImage(ImageBlock block, Room? caption, Room? next)
        {
            var (width, height) = ResolveFlowImageSize(block, _frameWidth);

            if (height > ContentHeight + Tolerance)
            {
                throw new InvalidOperationException(
                    $"blocks[{block.Index}] image '{block.ImagePath}' is {height / Cm:0.##} cm tall and does not fit " +
                    $"on a page ({ContentHeight / Cm:0.##} cm available).");
            }

            // With its caption when they fit on a page together.
            if (next is { } room && FitsOnAPage(room.Height, NotesHeight(room.Lines)))
            {
                EnsureRoom(room.Height, NotesHeight(room.Lines));
            }
            else if (caption is { } below && FitsOnAPage(height + below.Height, NotesHeight(below.Lines)))
            {
                EnsureRoom(height + below.Height, NotesHeight(below.Lines));
            }
            else
            {
                EnsureRoom(height);
            }

            var x = block.Alignment switch
            {
                TextAlignment.Center => _frameLeft + ((_frameWidth - width) / 2),
                TextAlignment.Right => _frameLeft + _frameWidth - width,
                _ => _frameLeft
            };

            Extend(x, _cursor, width, height);
            Placed(block, _cursor, _cursor + height, MarkerBaseline(_cursor));
            Emit(new ImageItem(block.ImagePath, x, _cursor, width, height));
            _cursor += height + (block.KeepWithCaption ? ImageSpaceAfter : block.SpaceAfter);
        }

        private void AddPositionedImageAt(ImageBlock block, FramePosition position)
        {
            var info = _resources.GetImage(block.ImagePath);
            var (width, height) = ResolveImageSize(block.Width, block.Height, block.KeepAspectRatio, info.NaturalWidth, info.NaturalHeight);
            Extend(position.Left, position.Top, width, height);
            if (position.Left + width > _pageWidth + Tolerance || position.Top + height > _pageHeight + Tolerance)
            {
                Overflow(
                    new LayoutBox(position.Left, position.Top, width, height),
                    block.DataPaths.FirstOrDefault(),
                    "The image reaches past the edge of the page.");
            }

            Emit(new ImageItem(block.ImagePath, position.Left, position.Top, width, height));
        }

        // A divider; <paramref name="next"/> is the room it needs with the start of the block after it.
        private void AddDivider(DividerBlock block, Room? next)
        {
            // One that is left out at the top of a page may end this one, without the block after it.
            var together = !block.LeaveOutAtPageTop && next is { } room &&
                FitsOnAPage(room.Height, NotesHeight(room.Lines)) && !Fits(room.Height, NotesHeight(room.Lines));
            if (together && !PageIsEmpty)
            {
                NewPage(PageBreakCause.KeepWithNext);
            }

            var height = HeightOf(block, _frameWidth, []);
            EnsureRoom(height);
            if (block.LeaveOutAtPageTop && AtPageTop && _startedByLayout && _columns is null)
            {
                return;
            }

            var top = _cursor;
            var color = block.Color ?? _accent;
            var width = block.Ornament is null ? Math.Min(block.Width ?? _frameWidth, _frameWidth) : _frameWidth;
            var left = block.Alignment switch
            {
                TextAlignment.Center => _frameLeft + ((_frameWidth - width) / 2),
                TextAlignment.Right => _frameLeft + _frameWidth - width,
                _ => _frameLeft,
            };
            Extend(left, top, width, height);
            if (block.Ornament is { } ornament)
            {
                var (lines, metrics) = MeasureText(ornament, _frameWidth);
                for (var i = 0; i < lines.Count; i++)
                {
                    PlaceLine(lines[i], metrics, ornament.Style.Face, ornament.Style.FontSize, _frameLeft, top + (i * metrics.LineHeight), color, color);
                }
            }
            else
            {
                Emit(new LineItem(left, top + (height / 2), left + width, top + (height / 2), height, color));
            }

            Placed(block, top, top + height, MarkerBaseline(top));
            _cursor = top + height + block.SpaceAfter;
        }

        private void AddTable(TableBlock table, Room? next)
        {
            var widths = ResolveColumnWidths(table.Columns, _frameWidth);

            RowLayout? header = null;
            if (table.HeaderRow)
            {
                header = LayoutRow(
                    table.Columns.Select(column => column.Header).ToArray(),
                    table.Columns,
                    widths,
                    HeaderText(table),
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
                var row = LayoutRow(table.Rows[rowIndex], table.Columns, widths, BodyText(table), BodyRowVerticalPadding);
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
            var startLines = (header?.Lines ?? []).Concat(rows.Take(1).SelectMany(row => row.Lines)).ToArray();
            var startHeight = headerHeight + firstRowHeight;
            if (rows.Count <= 1 && next is { } start && FitsOnAPage(startHeight + TableSpaceAfter + start.Height, NotesHeight(startLines.Concat(start.Lines))))
            {
                startHeight += TableSpaceAfter + start.Height;
                startLines = [.. startLines, .. start.Lines];
            }

            EnsureRoom(startHeight, NotesHeight(startLines));
            var partOnEmptyPage = PageIsEmpty;

            // The report lists the table's part on each page, then its rows. In the structure the header row is the
            // table's head; repeated on a later page it is page furniture. Without body rows (an empty rowsFrom) the
            // header row sits in the table itself: PDF/UA allows no THead without a TBody.
            var tableOrigin = _origin;
            var tableNode = _node;
            StructureNode? body = null;
            var tablePart = Part();
            var partStart = true;
            var rowsOnPage = 0;
            if (header is not null)
            {
                AddNotes(header.Lines, _cursor + header.Height + firstRowHeight);
                var head = tableNode is null ? null : rows.Count > 0 ? new StructureNode(StructureRole.THead, tableNode) : tableNode;
                PlaceRow(table, header, widths, HeaderText(table), table.HeaderBackground ?? _accent, table.HeaderColor ?? RgbColor.White, table.HeaderColor ?? RgbColor.White, HeaderRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex: null, head);
                partStart = false;
            }

            for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                // A row moves with the notes it refers to; alone on its page it stays, and its notes may be split.
                var notes = NotesHeight(rows[rowIndex].Lines);

                // The last row moves along with the start of the block after a table that stays with it.
                var movesAlong = rowIndex > 0 && rowIndex == rows.Count - 1 && next is { } following &&
                    NotesHeight(rows[rowIndex].Lines.Concat(following.Lines)) is var allNotes &&
                    rows[rowIndex].Height + TableSpaceAfter + following.Height is var together &&
                    !Fits(together, allNotes) && FitsOnAPage(headerHeight + together, allNotes);
                if (!(partOnEmptyPage && rowsOnPage == 0) && (movesAlong || !Fits(rows[rowIndex].Height, notes)))
                {
                    Begin(tableOrigin);
                    NewPage(PageBreakCause.Content);
                    EnsureRoom(headerHeight + rows[rowIndex].Height, notes);
                    partOnEmptyPage = PageIsEmpty;
                    rowsOnPage = 0;
                    tablePart = Part();
                    partStart = true;
                    if (header is not null)
                    {
                        AddEvent(new LayoutEvent(
                            LayoutEventType.HeaderRepeated,
                            CurrentPage + 1,
                            new LayoutBox(_frameLeft, _cursor, widths.Sum(), header.Height),
                            tableOrigin.Line,
                            dataPath: null,
                            "The table's header row is repeated at the top of the page."));
                        PlaceRow(table, header, widths, HeaderText(table), table.HeaderBackground ?? _accent, table.HeaderColor ?? RgbColor.White, table.HeaderColor ?? RgbColor.White, HeaderRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex: null, group: null);
                        partStart = false;
                    }
                }

                AddNotes(rows[rowIndex].Lines, _cursor + rows[rowIndex].Height);
                rowsOnPage++;
                RgbColor? fill = table.Zebra && rowIndex % 2 == 1 ? ZebraColor : null;
                if (tableNode is not null)
                {
                    body ??= new StructureNode(StructureRole.TBody, tableNode);
                }

                PlaceRow(table, rows[rowIndex], widths, BodyText(table), fill, table.BodyColor ?? _text, _accent, BodyRowVerticalPadding, table.Borders, partStart, tablePart, rowIndex, body);
                partStart = false;
            }

            Begin(tableOrigin);
            _node = tableNode;
            _cursor += TableSpaceAfter;
        }

        // The row's lines share one height and ascent: the largest over the row's face and the faces its cells use.
        private RowLayout LayoutRow(
            IReadOnlyList<IReadOnlyList<StyledText>> values,
            IReadOnlyList<TableColumn> columns,
            IReadOnlyList<double> widths,
            TextStyle text,
            double verticalPadding)
        {
            var cells = new IReadOnlyList<TextLine>[columns.Count];
            var maxLines = 1;

            for (var column = 0; column < columns.Count; column++)
            {
                var value = column < values.Count ? values[column] : [];
                var cellWidth = Math.Max(1, widths[column] - (2 * CellHorizontalPadding));
                cells[column] = TextLayouter.Layout(value, _resources.GetFont, text.FontSize, cellWidth, columns[column].Alignment, fallback: Fallbacks);
                maxLines = Math.Max(maxLines, cells[column].Count);
            }

            var metrics = LineMetrics.Of(values.SelectMany(cell => cell).Select(span => span.Style).Append(text.Face), text.FontSize, _resources);
            var height = (maxLines * metrics.LineHeight) + (2 * verticalPadding);
            return new RowLayout(cells, metrics, height);
        }

        private void PlaceRow(
            TableBlock table,
            RowLayout row,
            IReadOnlyList<double> widths,
            TextStyle text,
            RgbColor? fill,
            RgbColor textColor,
            RgbColor linkColor,
            double verticalPadding,
            TableBorders borders,
            bool firstOnPage,
            PartBuilder? tablePart,
            int? rowIndex,
            StructureNode? group)
        {
            // The row's element in its group (head or body), a cell element per column; none for a repeated header.
            var tableNode = _node;
            var structureRow = group is null ? null : new StructureNode(StructureRole.TR, group);
            _node = null;
            var tableWidth = widths.Sum();
            var left = _frameLeft;
            var tableLine = _origin.Line;
            Begin(new Origin(LayoutBlockKind.TableRow, tableLine, [], rowIndex));
            tablePart?.Extend(left + ShiftOf(CurrentPage), _cursor, tableWidth, row.Height);
            Extend(left, _cursor, tableWidth, row.Height);
            if (fill is { } fillColor)
            {
                // Below the previous row's rule, which is centred on this row's top edge and already drawn; the rule of
                // a first row is drawn after its fill.
                var inset = borders == TableBorders.Rows && !firstOnPage ? TableBorderWidth / 2 : 0;
                Emit(new RectangleItem(left, _cursor + inset, tableWidth, row.Height - inset, fillColor, null, 0));
            }

            if (borders == TableBorders.Rows)
            {
                // A rule above the first row of every page part and under every row.
                if (firstOnPage)
                {
                    Emit(new LineItem(left, _cursor, left + tableWidth, _cursor, TableBorderWidth, RgbColor.Black));
                }

                var bottom = _cursor + row.Height;
                Emit(new LineItem(left, bottom, left + tableWidth, bottom, TableBorderWidth, RgbColor.Black));
            }

            var x = left;
            for (var column = 0; column < widths.Count; column++)
            {
                _node = structureRow is null ? null : new StructureNode(rowIndex is null ? StructureRole.TH : StructureRole.TD, structureRow);
                _openLink = null;
                var lines = row.Cells[column];
                for (var i = 0; i < lines.Count; i++)
                {
                    var top = _cursor + verticalPadding + (i * row.Metrics.LineHeight);
                    PlaceLine(lines[i], row.Metrics, text.Face, text.FontSize, x + CellHorizontalPadding, top, textColor, linkColor);
                    if (lines[i].Overflow)
                    {
                        Overflow(
                            new LayoutBox(x, _cursor, widths[column], row.Height),
                            lines[i].OverflowPath,
                            "A word is broken because it doesn't fit its table column.");
                    }
                }

                if (borders == TableBorders.Grid)
                {
                    Emit(new RectangleItem(x, _cursor, widths[column], row.Height, null, RgbColor.Black, TableBorderWidth));
                }

                x += widths[column];
            }

            _node = tableNode;
            Placed(table, _cursor, _cursor + row.Height, MarkerBaseline(_cursor + verticalPadding));
            _cursor += row.Height;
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
                Extend(left, lineTop, _width, lineHeight);
                PlaceLine(lines[i], new LineMetrics(lineHeight, font.Ascent * fontSize), style, fontSize, left, lineTop, color, color);
            }
        }

        private void PlaceLine(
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

            // In the structure, each link is a Link element in the block's element: neighbouring segments with the
            // same link share it, and so does a link continued from the end of the previous line.
            var content = _node;
            var links = new StructureNode?[line.Segments.Count];
            for (var index = 0; index < line.Segments.Count; index++)
            {
                var segment = line.Segments[index];
                if (content is not null && segment.Link is { } uri)
                {
                    links[index] = index > 0 && line.Segments[index - 1].Link == uri ? links[index - 1]
                        : index == 0 && _openLink is { } open && open.Uri == uri && open.Node.Parent == content ? open.Node
                        : new StructureNode(StructureRole.Link, content);
                }

                _node = links[index] ?? content;
                Emit(new TextRun(
                    segment.Text,
                    segment.Style ?? style,
                    segment.Superscript ? fontSize * TextLayouter.SuperscriptScale : fontSize,
                    left + segment.Offset,
                    segment.Superscript ? baseline - (fontSize * TextLayouter.SuperscriptRise) : baseline,
                    segment.Width,
                    segment.Link is null ? color : linkColor)
                {
                    Segments = segment.Sources,
                    LineTop = top,
                    LineHeight = metrics.LineHeight
                });
            }

            _openLink = line.Segments.Count != 0 && line.Segments[^1].Link is { } last && links[^1] is { } lastNode
                ? (lastNode, last)
                : null;

            // One clickable area per run of neighbouring segments with the same link, over the line's height.
            for (var i = 0; i < line.Segments.Count; i++)
            {
                if (line.Segments[i].Link is not { } link)
                {
                    continue;
                }

                var first = line.Segments[i];
                _node = links[i] ?? content;
                while (i + 1 < line.Segments.Count && line.Segments[i + 1].Link == link)
                {
                    i++;
                }

                var end = line.Segments[i];
                // A reference to a note goes to the copy on its page.
                var target = _bandPage is null && link[0] == '#' && _noteCopies.TryGetValue(link[1..], out var note) ? "#" + note.Anchor : link;
                Emit(new LinkItem(target, left + first.Offset, top, end.Offset + end.Width - first.Offset, metrics.LineHeight));
            }

            _node = content;
        }

        /// <summary>
        /// The line height and ascent (points) of a text block: the largest over the faces its spans use, so a line
        /// mixing faces never overlaps the next. Text in one face keeps that face's metrics.
        /// </summary>
        private readonly record struct LineMetrics(double LineHeight, double Ascent)
        {
            public static LineMetrics Of(TextBlock block, ILayoutResources resources) =>
                Of(block.Spans.Select(span => span.Style).Append(block.Style.Face), block.Style.FontSize, resources)
                    .At(block.LineHeight, block.Style.FontSize);

            /// <summary>
            /// These metrics with a line height of <paramref name="factor"/> times the font size, the difference split
            /// above and below the text (half-leading); unchanged without a factor.
            /// </summary>
            public LineMetrics At(double? factor, double fontSize) =>
                factor is { } value ? new LineMetrics(value * fontSize, Ascent + (((value * fontSize) - LineHeight) / 2)) : this;

            public static LineMetrics Of(IEnumerable<FontStyle> faces, double fontSize, ILayoutResources resources)
            {
                var fonts = faces.Distinct().Select(resources.GetFont).ToArray();
                return new LineMetrics(
                    fonts.Max(font => font.LineHeight(fontSize)),
                    fonts.Max(font => font.Ascent * fontSize));
            }
        }

        /// <summary>The bands a page keeps.</summary>
        private readonly record struct PageBands(bool Header, bool Footer, bool PageNumber)
        {
            public static PageBands All => new(true, true, true);

            public static PageBands None => new(false, false, false);
        }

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
                var lines = string.IsNullOrWhiteSpace(resolved) ? [] : BandLayout(resolved);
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

        private sealed record QuoteRule(LayoutContainer Container, int Page, double X, double Top, double Bottom)
        {
            /// <summary>The left edge of the quote's box (points).</summary>
            public double Left { get; init; }

            /// <summary>The right edge of the quote's box (points).</summary>
            public double Right { get; init; }

            /// <summary>The index of the page's first item of the quote, where its box goes (under the text).</summary>
            public int ItemIndex { get; init; }
        }

        // The data path of the first placeholder text in lines, if any.
        private static string? FirstPath(IReadOnlyList<TextLine> lines) =>
            lines.SelectMany(line => line.Segments).SelectMany(segment => segment.Sources).Select(source => source.DataPath).FirstOrDefault();

        /// <summary>What is being placed, for the report: its kind (none for a spacer), line, data paths and table row.</summary>
        // A positioned block with pages=all|following, placed again on every page from FirstPage (0-based) on.
        private sealed record RepeatedBlock(LayoutBlock Block, FramePosition Position, Origin Origin, int FirstPage);

        private sealed record Origin(LayoutBlockKind? Kind, int? Line, IReadOnlyList<string> DataPaths, int? Row)
        {
            public static Origin None { get; } = new(null, null, [], null);
        }

        /// <summary>A block's part on one page while it is placed: its items and the union of its boxes.</summary>
        private sealed class PartBuilder(LayoutBlockKind kind, int? line, IReadOnlyList<string> dataPaths, int? row, int page)
        {
            private double _left = double.PositiveInfinity;
            private double _top = double.PositiveInfinity;
            private double _right = double.NegativeInfinity;
            private double _bottom = double.NegativeInfinity;

            public int Page { get; } = page;

            public List<LaidOutItem> Items { get; } = [];

            public bool Placed => Items.Count != 0 || !double.IsPositiveInfinity(_left);

            public void Extend(double x, double y, double width, double height)
            {
                _left = Math.Min(_left, x);
                _top = Math.Min(_top, y);
                _right = Math.Max(_right, x + width);
                _bottom = Math.Max(_bottom, y + height);
            }

            public PlacedBlock Build()
            {
                var box = double.IsPositiveInfinity(_left)
                    ? new LayoutBox(0, 0, 0, 0)
                    : new LayoutBox(_left, _top, _right - _left, _bottom - _top);
                return new PlacedBlock(kind, line, box, Items, dataPaths, row);
            }
        }

        private sealed record RowLayout(IReadOnlyList<IReadOnlyList<TextLine>> Cells, LineMetrics Metrics, double Height)
        {
            public IEnumerable<TextLine> Lines => Cells.SelectMany(cell => cell);
        }
    }
}
