namespace Net.Code.Pdf.Templating.Models;

public sealed class DocumentTemplateSpec
{
    public string? DocumentTitle { get; init; }

    public DocumentPageSpec? Page { get; init; }

    public DocumentThemeSpec? Theme { get; init; }

    public List<DocumentBlockSpec> Blocks { get; init; } = [];
}
