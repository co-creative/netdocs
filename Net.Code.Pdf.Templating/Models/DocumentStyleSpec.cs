namespace Net.Code.Pdf.Templating.Models;

/// <summary>
/// The look of one Markdown element (<c>styles.h1</c>, <c>styles.table.body</c>, ...): every property is optional, and
/// an unset one is taken from the style below it (see <see cref="Over"/>).
/// </summary>
internal sealed class DocumentStyleSpec
{
    public static DocumentStyleSpec Empty { get; } = new();

    public string? FontName { get; init; }

    public double? FontSize { get; init; }

    public bool? Bold { get; init; }

    public bool? Italic { get; init; }

    /// <summary>The text colour, <c>#RRGGBB</c>.</summary>
    public string? Color { get; init; }

    public string? Alignment { get; init; }

    public double? SpaceBeforeCm { get; init; }

    public double? SpaceAfterCm { get; init; }

    /// <summary>The fill of a table's header row or of a block quote, <c>#RRGGBB</c>.</summary>
    public string? Background { get; init; }

    /// <summary>The line height as a multiple of the font size (1 to 3); null for the font's own line spacing.</summary>
    public double? LineHeight { get; init; }

    /// <summary>Automatic hyphenation: <c>true</c> (the culture's language), <c>false</c> or a language; null for the theme's.</summary>
    public string? Hyphenate { get; init; }

    /// <summary>Whether the lines of justified text are broken for even spaces; null for the theme's.</summary>
    public bool? EvenSpacing { get; init; }

    /// <summary>The indent of a paragraph's first line after another paragraph (cm).</summary>
    public double? FirstLineIndentCm { get; init; }

    /// <summary>A block quote's border: <c>left</c> (the rule), <c>box</c> or <c>none</c>.</summary>
    public string? Border { get; init; }

    /// <summary>The colour of a block quote's rule or frame, <c>#RRGGBB</c>; null for the accent colour.</summary>
    public string? BorderColor { get; init; }

    /// <summary>The space between a block quote's box and its text (cm).</summary>
    public double? PaddingCm { get; init; }

    /// <summary>The space above a whole block quote, outside its box (cm).</summary>
    public double? BoxSpaceBeforeCm { get; init; }

    /// <summary>The space below a whole block quote, outside its box (cm).</summary>
    public double? BoxSpaceAfterCm { get; init; }

    /// <summary>Whether the paragraph, code block, quote or list item stays on one page when it fits on one.</summary>
    public bool? KeepTogether { get; init; }

    /// <summary>Whether the paragraph, code block, quote or list item stays with the start of the block after it.</summary>
    public bool? KeepWithNext { get; init; }

    /// <summary>False leaves the header text out on a heading's page.</summary>
    public bool? ShowHeader { get; init; }

    /// <summary>False leaves the footer text and the page number out on a heading's page.</summary>
    public bool? ShowFooter { get; init; }

    /// <summary>False leaves the page number out on a heading's page.</summary>
    public bool? ShowPageNumber { get; init; }

    /// <summary>Whether a heading starts a page: <c>true</c>, <c>right</c>, <c>left</c> or <c>false</c>.</summary>
    public string? PageBreakBefore { get; init; }

    /// <summary>A divider's thickness (points).</summary>
    public double? Thickness { get; init; }

    /// <summary>A divider's width (cm); null for the text width.</summary>
    public double? WidthCm { get; init; }

    /// <summary>The text a divider prints instead of its line, such as <c>* * *</c>.</summary>
    public string? Text { get; init; }

    /// <summary>False leaves a divider out where a page ends just before it.</summary>
    public bool? AtPageTop { get; init; }

    /// <summary>This style on top of <paramref name="below"/>: what this one sets wins, the rest comes from below.</summary>
    public DocumentStyleSpec Over(DocumentStyleSpec? below) => below is null ? this : new DocumentStyleSpec
    {
        FontName = FontName ?? below.FontName,
        FontSize = FontSize ?? below.FontSize,
        Bold = Bold ?? below.Bold,
        Italic = Italic ?? below.Italic,
        Color = Color ?? below.Color,
        Alignment = Alignment ?? below.Alignment,
        SpaceBeforeCm = SpaceBeforeCm ?? below.SpaceBeforeCm,
        SpaceAfterCm = SpaceAfterCm ?? below.SpaceAfterCm,
        Background = Background ?? below.Background,
        LineHeight = LineHeight ?? below.LineHeight,
        Hyphenate = Hyphenate ?? below.Hyphenate,
        EvenSpacing = EvenSpacing ?? below.EvenSpacing,
        FirstLineIndentCm = FirstLineIndentCm ?? below.FirstLineIndentCm,
        Border = Border ?? below.Border,
        BorderColor = BorderColor ?? below.BorderColor,
        PaddingCm = PaddingCm ?? below.PaddingCm,
        BoxSpaceBeforeCm = BoxSpaceBeforeCm ?? below.BoxSpaceBeforeCm,
        BoxSpaceAfterCm = BoxSpaceAfterCm ?? below.BoxSpaceAfterCm,
        KeepTogether = KeepTogether ?? below.KeepTogether,
        KeepWithNext = KeepWithNext ?? below.KeepWithNext,
        ShowHeader = ShowHeader ?? below.ShowHeader,
        ShowFooter = ShowFooter ?? below.ShowFooter,
        ShowPageNumber = ShowPageNumber ?? below.ShowPageNumber,
        PageBreakBefore = PageBreakBefore ?? below.PageBreakBefore,
        Thickness = Thickness ?? below.Thickness,
        WidthCm = WidthCm ?? below.WidthCm,
        Text = Text ?? below.Text,
        AtPageTop = AtPageTop ?? below.AtPageTop,
    };

    /// <summary>The properties that are set, by their front matter names, in a fixed order.</summary>
    public IEnumerable<(string Property, object Value)> SetProperties() =>
        new (string Property, object? Value)[]
        {
            ("fontName", FontName),
            ("fontSize", FontSize),
            ("bold", Bold),
            ("italic", Italic),
            ("color", Color),
            ("alignment", Alignment),
            ("spaceBefore", SpaceBeforeCm),
            ("spaceAfter", SpaceAfterCm),
            ("background", Background),
            ("lineHeight", LineHeight),
            ("hyphenate", Hyphenate),
            ("evenSpacing", EvenSpacing),
            ("firstLineIndent", FirstLineIndentCm),
            ("border", Border),
            ("borderColor", BorderColor),
            ("padding", PaddingCm),
            ("boxSpaceBefore", BoxSpaceBeforeCm),
            ("boxSpaceAfter", BoxSpaceAfterCm),
            ("keepTogether", KeepTogether),
            ("keepWithNext", KeepWithNext),
            ("pageBreakBefore", PageBreakBefore),
            ("header", ShowHeader),
            ("footer", ShowFooter),
            ("pageNumber", ShowPageNumber),
            ("thickness", Thickness),
            ("width", WidthCm),
            ("text", Text),
            ("atPageTop", AtPageTop),
        }
        .Where(entry => entry.Value is not null)
        .Select(entry => (entry.Property, entry.Value!));
}

/// <summary>The elements of the <c>styles</c> section and the properties each one takes.</summary>
internal static class DocumentStyles
{
    private static readonly string[] Text = ["fontName", "fontSize", "bold", "italic", "color", "alignment", "spaceBefore", "spaceAfter", "lineHeight", "hyphenate", "evenSpacing"];

    /// <summary>The properties of text, which a <c>:::paragraph</c> takes as attributes as well.</summary>
    public static IReadOnlyList<string> TextProperties => Text;

    private static readonly string[] Heading = [.. Text, "pageBreakBefore", "header", "footer", "pageNumber"];

    /// <summary>The elements in the order the docs list them, with their properties.</summary>
    public static IReadOnlyList<(string Element, string[] Properties)> Elements { get; } =
    [
        ("heading", Heading),
        ("h1", Heading),
        ("h2", Heading),
        ("h3", Heading),
        ("h4", Heading),
        ("h5", Heading),
        ("h6", Heading),
        ("paragraph", [.. Text, "firstLineIndent", "keepTogether", "keepWithNext"]),
        ("list", [.. Text, "keepTogether", "keepWithNext"]),
        ("quote", [.. Text, "background", "border", "borderColor", "padding", "boxSpaceBefore", "boxSpaceAfter", "keepTogether", "keepWithNext"]),
        ("image", ["alignment", "spaceBefore", "spaceAfter"]),
        ("caption", Text),
        ("footnote", Text),
        ("code", ["fontName", "fontSize", "color", "spaceBefore", "spaceAfter", "keepTogether", "keepWithNext"]),
        ("divider", ["color", "thickness", "width", "alignment", "text", "fontName", "fontSize", "spaceBefore", "spaceAfter", "atPageTop"]),
        ("table.header", ["fontName", "fontSize", "bold", "italic", "color", "background"]),
        ("table.body", ["fontName", "fontSize", "bold", "italic", "color"]),
    ];

    /// <summary>The properties of <paramref name="element"/> (case-insensitive), or null for an unknown element.</summary>
    public static string[]? PropertiesOf(string element) =>
        Elements.FirstOrDefault(entry => entry.Element.Equals(element, StringComparison.OrdinalIgnoreCase)).Properties;

    /// <summary>The element's name as the docs write it.</summary>
    public static string NameOf(string element) =>
        Elements.First(entry => entry.Element.Equals(element, StringComparison.OrdinalIgnoreCase)).Element;
}
