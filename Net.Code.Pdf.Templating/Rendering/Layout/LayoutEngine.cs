using System.Globalization;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using Net.Code.Pdf.Templating.Services;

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

    public const double NotesOverhead = NotesSpaceBefore + NotesRuleThickness + NotesSpaceAfterRule;

    public const double Tolerance = 1e-6;

    /// <summary>The fewest lines of a split paragraph on each page.</summary>
    public const int LinesPerPage = 2;

    /// <summary>A paragraph of up to this many lines isn't split: neither part would keep two lines.</summary>
    public const int WholeLines = (2 * LinesPerPage) - 1;

    // The page number used to measure the page number band before the page count is known.
    public const int WidestPageNumber = 99999;

    /// <summary>The most times a document is laid out for the marks of its page notes; crowded pages take up to seven.</summary>
    private const int MaximumLayouts = 50;

    /// <summary>
    /// Lays out every block; <paramref name="cancellationToken"/> is checked before every block. The marks of page notes beside
    /// endnotes depend on the pages, and their width can change the pages: such a document is laid out until they agree.
    /// </summary>
    public static LaidOutDocument Layout(
        DocumentTemplateSpec spec,
        ILayoutResources resources,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(resources);

        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var note in spec.Blocks.Where(block => block.FootnoteLabel is not null))
        {
            labels[note.Id!] = note.FootnoteLabel!;
        }

        if (labels.Count == 0)
        {
            return Layout(spec, spec.Blocks, resources, cancellationToken);
        }

        var marks = labels.Keys.ToDictionary(id => id, _ => 1, StringComparer.Ordinal);
        for (var layout = 1; ; layout++)
        {
            var document = Layout(spec, BookBlocks.WithMarks(spec.Blocks, marks), resources, cancellationToken);
            var next = NoteMarks.Next(document.PageNotes, labels, marks, keep: layout > 2);
            if (layout == MaximumLayouts || next.All(note => marks[note.Key] == note.Value))
            {
                return document;
            }

            marks = next;
        }
    }

    private static LaidOutDocument Layout(
        DocumentTemplateSpec spec,
        IReadOnlyList<DocumentBlockSpec> specs,
        ILayoutResources resources,
        CancellationToken cancellationToken)
    {
        var state = new LayoutState(spec, resources);
        var blocks = LayoutBlockMapper.Map(specs, state.BaseFontSize, resources.GetFont(FontStyle.Regular), spec.Styles, spec.Theme?.LineHeight, resources);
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
}
