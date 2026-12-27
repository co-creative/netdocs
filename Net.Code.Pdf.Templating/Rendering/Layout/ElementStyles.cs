using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// The effective style of a block: the built-in look, then the template's <c>styles</c>. For a heading:
/// <c>heading</c>, then its level. For a paragraph: <c>paragraph</c>, then the <c>quote</c> or <c>list</c> of every
/// container it is in, outermost first. A directive's own attributes (on the block) win over all of it; callers apply
/// them.
/// </summary>
internal static class ElementStyles
{
    /// <summary>The highest heading level the format renders.</summary>
    public const int MaxHeadingLevel = 6;

    private static readonly double[] HeadingSizes = [18, 14, 12, 11, 10, 10];

    // The space above a heading, more than the space below it so it goes with its own text.
    private static readonly double[] HeadingSpacesBeforeCm = [0.5, 0.4, 0.3, 0.2, 0.2, 0.2];

    // Spacing after flow blocks, as with the previous (MigraDoc) renderer.
    private const double HeadingSpaceAfterCm = 0.25;
    private const double ParagraphSpaceAfterCm = 0.15;

    public static DocumentStyleSpec Heading(int level, double baseFontSize, IReadOnlyDictionary<string, DocumentStyleSpec> styles)
    {
        var builtIn = new DocumentStyleSpec
        {
            FontSize = HeadingSizes[Math.Clamp(level, 1, MaxHeadingLevel) - 1],
            Bold = true,
            Italic = false,
            SpaceBeforeCm = HeadingSpacesBeforeCm[Math.Clamp(level, 1, MaxHeadingLevel) - 1],
            SpaceAfterCm = HeadingSpaceAfterCm,
        };
        return Of(styles, $"h{Math.Clamp(level, 1, MaxHeadingLevel)}").Over(Of(styles, "heading").Over(builtIn));
    }

    /// <summary>
    /// The space before a heading (cm) when the <c>styles</c> set it. Only that stays at the top of a page the heading
    /// starts; the built-in space is left out there, as at the top of every page.
    /// </summary>
    public static double? HeadingSpaceBefore(int level, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        Of(styles, $"h{Math.Clamp(level, 1, MaxHeadingLevel)}").SpaceBeforeCm ?? Of(styles, "heading").SpaceBeforeCm;

    public static DocumentStyleSpec Paragraph(
        IReadOnlyList<DocumentContainerSpec>? containers,
        double baseFontSize,
        IReadOnlyDictionary<string, DocumentStyleSpec> styles)
    {
        var style = Of(styles, "paragraph").Over(BodyText(baseFontSize));
        foreach (var container in (containers ?? []).Where(container => container.Kind != DocumentContainerKind.Column))
        {
            style = Of(styles, container.Kind == DocumentContainerKind.Quote ? "quote" : "list").Over(style);
        }

        return style;
    }

    /// <summary>The size of a caption relative to its paragraph style.</summary>
    public const double CaptionScale = 0.85;

    private const double CaptionSpaceAfterCm = 0.25;

    /// <summary>
    /// An image's caption: <c>caption</c> over the built-in caption look (0.85 times the paragraph size, no indent)
    /// over the paragraph style of its place.
    /// </summary>
    public static DocumentStyleSpec Caption(
        IReadOnlyList<DocumentContainerSpec>? containers,
        double baseFontSize,
        IReadOnlyDictionary<string, DocumentStyleSpec> styles)
    {
        var paragraph = Paragraph(containers, baseFontSize, styles);
        var builtIn = new DocumentStyleSpec
        {
            FontSize = paragraph.FontSize!.Value * CaptionScale,
            SpaceBeforeCm = 0,
            SpaceAfterCm = CaptionSpaceAfterCm,
        };
        return Of(styles, "caption").Over(builtIn.Over(paragraph));
    }

    /// <summary>
    /// A note: <c>footnote</c> over the style of its place (a list item); at the bottom of a page it is smaller by
    /// default, as a caption is.
    /// </summary>
    public static DocumentStyleSpec Footnote(
        IReadOnlyList<DocumentContainerSpec>? containers,
        double baseFontSize,
        IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        Footnote(Paragraph(containers, baseFontSize, styles), containers?.Select(container => container.List?.Notes).LastOrDefault(), styles);

    /// <summary>The style of the numbers of a list of notes: that of the notes.</summary>
    public static DocumentStyleSpec FootnoteMarker(DocumentNotePlace place, double baseFontSize, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        Footnote(ListMarker(baseFontSize, styles), place, styles);

    private static DocumentStyleSpec Footnote(DocumentStyleSpec below, DocumentNotePlace? place, IReadOnlyDictionary<string, DocumentStyleSpec> styles)
    {
        var builtIn = place == DocumentNotePlace.PageBottom ? new DocumentStyleSpec { FontSize = below.FontSize!.Value * CaptionScale } : DocumentStyleSpec.Empty;
        return Of(styles, "footnote").Over(builtIn.Over(below));
    }

    /// <summary>The style of a list's markers: the list's own, over the paragraph style.</summary>
    public static DocumentStyleSpec ListMarker(double baseFontSize, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        Of(styles, "list").Over(Of(styles, "paragraph").Over(BodyText(baseFontSize)));

    public static DocumentStyleSpec Code(double baseFontSize, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        Of(styles, "code").Over(new DocumentStyleSpec { FontSize = baseFontSize, SpaceBeforeCm = 0, SpaceAfterCm = ParagraphSpaceAfterCm });

    public static DocumentStyleSpec TableHeader(double baseFontSize, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        Of(styles, "table.header").Over(new DocumentStyleSpec { FontSize = baseFontSize, Bold = true, Italic = false });

    public static DocumentStyleSpec TableBody(double baseFontSize, IReadOnlyDictionary<string, DocumentStyleSpec> styles) =>
        Of(styles, "table.body").Over(new DocumentStyleSpec { FontSize = baseFontSize, Bold = false, Italic = false });

    /// <summary>The style of a heading, paragraph or code block; null for other blocks.</summary>
    public static DocumentStyleSpec? Of(DocumentBlockSpec block, double baseFontSize, IReadOnlyDictionary<string, DocumentStyleSpec> styles)
    {
        if (Is(block, DocumentBlockTypes.Heading))
        {
            return Heading(block.Level ?? 1, baseFontSize, styles);
        }

        if (Is(block, DocumentBlockTypes.Paragraph) || Is(block, DocumentBlockTypes.EmptyItem))
        {
            return Paragraph(block.Containers, baseFontSize, styles);
        }

        return Is(block, DocumentBlockTypes.Code) ? Code(baseFontSize, styles) : null;
    }

    private static bool Is(DocumentBlockSpec block, string type) => block.Type.Equals(type, StringComparison.OrdinalIgnoreCase);

    private static DocumentStyleSpec BodyText(double baseFontSize) => new()
    {
        FontSize = baseFontSize,
        Bold = false,
        Italic = false,
        SpaceBeforeCm = 0,
        SpaceAfterCm = ParagraphSpaceAfterCm,
    };

    private static DocumentStyleSpec Of(IReadOnlyDictionary<string, DocumentStyleSpec> styles, string element) =>
        styles.TryGetValue(element, out var style) ? style : DocumentStyleSpec.Empty;
}
