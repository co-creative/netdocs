using System.Globalization;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

internal sealed class MarkdownTemplateDefinition
{
    public string? DocumentTitleTemplate { get; init; }

    /// <summary>The line of <c>documentTitle</c> in the front matter (1 when it isn't set).</summary>
    public int DocumentTitleLine { get; init; } = 1;

    public DocumentPageSpec? Page { get; init; }

    public DocumentThemeSpec? Theme { get; init; }

    public IReadOnlyList<DocumentFontFamilySpec> Fonts { get; init; } = [];

    /// <summary>The front matter <c>culture</c>; <see langword="null"/> means the invariant culture.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>The front matter <c>conformance</c>; <see langword="null"/> means none.</summary>
    public PdfConformance? Conformance { get; init; }

    /// <summary>The front matter <c>outline</c>: the heading levels of the PDF outline; 0 for none.</summary>
    public int OutlineLevels { get; init; }

    /// <summary>The front matter <c>tagged</c>; <see langword="null"/> means untagged (unless <see cref="Accessibility"/> is set).</summary>
    public bool? Tagged { get; init; }

    /// <summary>The front matter <c>accessibility</c>; <see langword="null"/> means none.</summary>
    public PdfAccessibility? Accessibility { get; init; }

    /// <summary>The <c>styles</c> section (with the brand's), by element name, case-insensitive.</summary>
    public IReadOnlyDictionary<string, DocumentStyleSpec> Styles { get; init; } =
        new Dictionary<string, DocumentStyleSpec>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The front matter <c>markdown</c> section: how newlines and blank lines render.</summary>
    public MarkdownSettings Markdown { get; init; } = MarkdownSettings.Default;

    /// <summary>The front matter <c>data</c> section: the declared shape of a record, or <see langword="null"/>.</summary>
    public DataShape? Data { get; init; }

    /// <summary>The front matter <c>checks</c> section, in order; empty without one.</summary>
    public IReadOnlyList<Checks.TemplateCheck> Checks { get; init; } = [];

    /// <summary>The line of every front matter key and section, by dotted path (case-insensitive).</summary>
    public IReadOnlyDictionary<string, int> FrontMatterLines { get; init; } = new Dictionary<string, int>();

    /// <summary>The brand file the template uses (<c>brand:</c>), or <see langword="null"/>.</summary>
    public TemplateBrand? Brand { get; init; }

    /// <summary>
    /// The look values the template and its brand set (not the defaults), each with its source and line: the brand's
    /// first, then the template's.
    /// </summary>
    public IReadOnlyList<LookValue> Look { get; init; } = [];

    public List<MarkdownTemplateNode> Nodes { get; init; } = [];

    /// <summary>The footnote definitions, in template order.</summary>
    public IReadOnlyList<MarkdownFootnoteNode> Footnotes { get; init; } = [];

    /// <summary>The template's warnings, by line.</summary>
    public IReadOnlyList<TemplateWarning> Warnings { get; init; } = [];

    /// <summary>The images without alternative text, as <c>DECORATIVE_IMAGE</c> warnings; reported under PDF/UA only.</summary>
    public IReadOnlyList<TemplateWarning> DecorativeImages { get; init; } = [];

    /// <summary>How the body was read, one entry per block in document order.</summary>
    public IReadOnlyList<TemplateOutlineEntry> Outline { get; init; } = [];
}

internal abstract record MarkdownTemplateNode(int LineNumber)
{
    /// <summary>
    /// Body lines of extra space before this block: its longest run of blank lines before it, minus one, with
    /// <c>markdown.blankLines: space</c> (0 for the first block of its container, and with <c>collapse</c>).
    /// </summary>
    public int ExtraLinesBefore { get; init; }
}

/// <summary>
/// The front matter <c>markdown</c> section. <see cref="Breaks"/>: a newline inside a paragraph is a line break (else
/// a space, as in CommonMark). <see cref="BlankLines"/>: each blank line beyond the first adds a line of space (else
/// any number of blank lines is one gap, as in CommonMark).
/// </summary>
internal sealed record MarkdownSettings(bool Breaks, bool BlankLines)
{
    public static MarkdownSettings Default { get; } = new(Breaks: true, BlankLines: true);
}

/// <summary>
/// A directive; <c>Spans</c> is the inline Markdown of a <c>:::paragraph</c> body, <c>Table</c> the pipe table of a
/// <c>:::table</c>. Both are null for other directives.
/// </summary>
internal sealed record MarkdownDirectiveNode(
    int LineNumber,
    string Name,
    IReadOnlyDictionary<string, string> Attributes,
    string Body,
    IReadOnlyList<TemplateSpan>? Spans = null,
    MarkdownTableNode? Table = null) : MarkdownTemplateNode(LineNumber);

/// <summary><c>:::each from=path</c>: its children, bound once for every item of the array at <see cref="From"/>.</summary>
internal sealed record MarkdownEachNode(
    int LineNumber,
    string From,
    IReadOnlyList<MarkdownTemplateNode> Children) : MarkdownTemplateNode(LineNumber);

internal sealed record MarkdownIfNode(
    int LineNumber,
    string Condition,
    IReadOnlyList<MarkdownTemplateNode> Children) : MarkdownTemplateNode(LineNumber);

/// <summary><c>:::group</c>: its children stay together, as <see cref="Group"/> says.</summary>
internal sealed record MarkdownGroupNode(
    int LineNumber,
    DocumentGroupSpec Group,
    IReadOnlyList<MarkdownTemplateNode> Children) : MarkdownWrapperNode(LineNumber, Children);

/// <summary>A directive whose blocks are bound as they are, each once: it only says where they go.</summary>
internal abstract record MarkdownWrapperNode(int LineNumber, IReadOnlyList<MarkdownTemplateNode> Children) : MarkdownTemplateNode(LineNumber);

/// <summary><c>:::columns</c>: its columns, some perhaps in an <c>:::if</c> or <c>:::each</c>, next to each other.</summary>
internal sealed record MarkdownColumnsNode(
    int LineNumber,
    double GapCm,
    string Alignment,
    IReadOnlyList<MarkdownTemplateNode> Children) : MarkdownWrapperNode(LineNumber, Children);

/// <summary><c>:::column</c>: the blocks of one column.</summary>
internal sealed record MarkdownColumnNode(
    int LineNumber,
    double? WidthCm,
    IReadOnlyList<MarkdownTemplateNode> Children) : MarkdownWrapperNode(LineNumber, Children);

/// <summary>A paragraph of inline Markdown, before binding.</summary>
internal sealed record MarkdownParagraphNode(int LineNumber, IReadOnlyList<TemplateSpan> Spans)
    : MarkdownTemplateNode(LineNumber);

/// <summary>A heading of inline Markdown, before binding.</summary>
internal sealed record MarkdownHeadingNode(int LineNumber, int Level, IReadOnlyList<TemplateSpan> Spans)
    : MarkdownTemplateNode(LineNumber)
{
    /// <summary>The id written as <c>{#id}</c> at the end of the heading, or null for one derived from its text.</summary>
    public string? Id { get; init; }

    /// <summary>What a <c>:::heading</c> sets over the style of its level; null for a Markdown heading.</summary>
    public DocumentStyleSpec? Look { get; init; }
}

/// <summary>A fenced or indented code block: literal text and placeholders, without its final line break.</summary>
internal sealed record MarkdownCodeNode(int LineNumber, IReadOnlyList<TemplateSpan> Spans)
    : MarkdownTemplateNode(LineNumber);

/// <summary>
/// A pipe table: per column its alignment (<c>Left</c>, <c>Center</c>, <c>Right</c> or <see langword="null"/>) and
/// header cell, then the body rows; every cell is inline Markdown.
/// </summary>
internal sealed record MarkdownTableNode(
    int LineNumber,
    IReadOnlyList<MarkdownTableColumn> Columns,
    IReadOnlyList<MarkdownTableRow> Rows) : MarkdownTemplateNode(LineNumber);

internal sealed record MarkdownTableColumn(string? Align, IReadOnlyList<TemplateSpan> Header);

internal sealed record MarkdownTableRow(int LineNumber, IReadOnlyList<IReadOnlyList<TemplateSpan>> Cells);

/// <summary>A thematic break (<c>---</c>, <c>***</c>, <c>___</c>): a divider.</summary>
internal sealed record MarkdownThematicBreakNode(int LineNumber) : MarkdownTemplateNode(LineNumber);

/// <summary>
/// An image alone in its paragraph (<c>![alt](path)</c>): a flow image at its natural size. <c>Path</c> is the
/// destination with its placeholders, bound like a <c>:::image</c> path; <c>Alt</c> the alternative text with its
/// placeholders (empty: a decorative image).
/// </summary>
/// <summary>An image alone in its paragraph.</summary>
internal sealed record MarkdownImageNode(int LineNumber, string Path, string Alt = "") : MarkdownTemplateNode(LineNumber)
{
    /// <summary>The image's title (<c>![alt](path "title")</c>) as inline Markdown, or empty.</summary>
    public IReadOnlyList<TemplateSpan> Caption { get; init; } = [];

    /// <summary>Where a click on the image goes (<c>[![alt](path)](destination)</c>); null for an image without a link.</summary>
    public TemplateLink? Link { get; init; }
}

/// <summary>A block quote and the blocks inside it.</summary>
internal sealed record MarkdownQuoteNode(int LineNumber, IReadOnlyList<MarkdownTemplateNode> Children)
    : MarkdownTemplateNode(LineNumber);

/// <summary>
/// A bullet list (<paramref name="Ordered"/> false) or an ordered list starting at <paramref name="Start"/> with
/// <paramref name="Delimiter"/> (<c>.</c> or <c>)</c>); <paramref name="Level"/> is its nesting among lists, from 1.
/// </summary>
internal sealed record MarkdownListNode(
    int LineNumber,
    bool Ordered,
    int Start,
    char Delimiter,
    bool Tight,
    int Level,
    IReadOnlyList<MarkdownListItemNode> Items) : MarkdownTemplateNode(LineNumber);

/// <summary>A list item and the blocks inside it.</summary>
internal sealed record MarkdownListItemNode(int LineNumber, IReadOnlyList<MarkdownTemplateNode> Children)
    : MarkdownTemplateNode(LineNumber);

[Flags]
internal enum TemplateSpanStyle
{
    None = 0,
    Italic = 1,
    Bold = 2,
    Code = 4,
}

internal enum TemplateSpanKind
{
    /// <summary>Literal text, printed as is: never a placeholder, never Markdown.</summary>
    Text,

    /// <summary>A placeholder's source (<c>{{ path | filter }}</c>); its bound value is literal text.</summary>
    Placeholder,

    /// <summary>A hard line break.</summary>
    LineBreak,

    /// <summary>A footnote reference; <see cref="TemplateSpan.Text"/> is the note's label. It prints its number.</summary>
    FootnoteReference,
}

/// <summary>A footnote definition (<c>[^label]: text</c>): its label and inline text, printed with the notes.</summary>
internal sealed record MarkdownFootnoteNode(int LineNumber, string Label, IReadOnlyList<TemplateSpan> Spans);

/// <summary>A run of inline content in one style, before binding.</summary>
internal sealed record TemplateSpan(TemplateSpanKind Kind, string Text, TemplateSpanStyle Style, TemplateLink? Link, int LineNumber);

/// <summary>
/// A link's destination, as literal text and placeholders. One instance per link in the template, so the spans of one
/// link can be told apart from those of an equal link next to it.
/// </summary>
internal sealed class TemplateLink(IReadOnlyList<(bool IsPlaceholder, string Text)> destination, int lineNumber)
{
    public IReadOnlyList<(bool IsPlaceholder, string Text)> Destination { get; } = destination;

    public int LineNumber { get; } = lineNumber;

    /// <summary>Whether the scheme comes from the data, so it can only be checked after binding.</summary>
    public bool SchemeFromData { get; init; }
}
