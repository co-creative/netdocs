using System.Globalization;
using Net.Code.Pdf.Templating.Abstractions;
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

    public string? DefaultParagraphAlignment { get; init; }

    /// <summary>The line of every front matter key and section, by dotted path (case-insensitive).</summary>
    public IReadOnlyDictionary<string, int> FrontMatterLines { get; init; } = new Dictionary<string, int>();

    public List<MarkdownTemplateNode> Nodes { get; init; } = [];
}

internal abstract record MarkdownTemplateNode(int LineNumber);

internal sealed record MarkdownParagraphNode(int LineNumber, string Text) : MarkdownTemplateNode(LineNumber);

internal sealed record MarkdownHeadingNode(int LineNumber, int Level, string Text) : MarkdownTemplateNode(LineNumber);

internal sealed record MarkdownDirectiveNode(
    int LineNumber,
    string Name,
    IReadOnlyDictionary<string, string> Attributes,
    string Body,
    MarkdownTableTemplate? TableTemplate = null) : MarkdownTemplateNode(LineNumber);

internal sealed record MarkdownIfNode(
    int LineNumber,
    string Condition,
    IReadOnlyList<MarkdownTemplateNode> Children) : MarkdownTemplateNode(LineNumber);

internal sealed record MarkdownTableTemplate(
    IReadOnlyList<MarkdownTableColumnTemplate> Columns,
    IReadOnlyList<string> Cells);

internal sealed record MarkdownTableColumnTemplate(
    string? Header,
    string? Align,
    double? WidthCm,
    int LineNumber);

/// <summary>A paragraph of inline Markdown, before binding (the CommonMark body; not yet used by templates).</summary>
internal sealed record MarkdownInlineParagraphNode(int LineNumber, IReadOnlyList<TemplateSpan> Spans)
    : MarkdownTemplateNode(LineNumber);

/// <summary>A heading of inline Markdown, before binding (the CommonMark body; not yet used by templates).</summary>
internal sealed record MarkdownInlineHeadingNode(int LineNumber, int Level, IReadOnlyList<TemplateSpan> Spans)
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
}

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
