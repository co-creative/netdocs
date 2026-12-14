namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentTemplateSpec
{
    public string? DocumentTitle { get; init; }

    public DocumentPageSpec? Page { get; init; }

    public DocumentThemeSpec? Theme { get; init; }

    /// <summary>Font families declared in the template, in declaration order.</summary>
    public IReadOnlyList<DocumentFontFamilySpec> Fonts { get; init; } = [];

    public List<DocumentBlockSpec> Blocks { get; init; } = [];
}
