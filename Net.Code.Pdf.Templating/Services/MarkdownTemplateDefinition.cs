using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Services;

internal sealed class MarkdownTemplateDefinition
{
    public string? DocumentTitleTemplate { get; init; }

    public DocumentPageSpec? Page { get; init; }

    public DocumentThemeSpec? Theme { get; init; }

    public IReadOnlyList<DocumentFontFamilySpec> Fonts { get; init; } = [];

    public string? DefaultParagraphAlignment { get; init; }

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
    string Header,
    string? Align,
    double? WidthCm);
