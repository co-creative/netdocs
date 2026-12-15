using Net.Code.Pdf.Templating;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The public API of Net.Code.Pdf.Templating is what <see cref="DocumentTemplate"/> callers need. A type that becomes
/// public by accident fails here; a deliberate addition updates the list (and the docs).
/// </summary>
public sealed class PublicApiSurfaceTests
{
    private static readonly string[] ExpectedPublicTypes =
    [
        "Net.Code.Pdf.Templating.Abstractions.AttachmentRelationship",
        "Net.Code.Pdf.Templating.Abstractions.PdfAttachment",
        "Net.Code.Pdf.Templating.Abstractions.PdfConformance",
        "Net.Code.Pdf.Templating.Abstractions.RenderSettings",
        "Net.Code.Pdf.Templating.Abstractions.TemplateOptions",
        "Net.Code.Pdf.Templating.Abstractions.TemplateWarning",
        "Net.Code.Pdf.Templating.Abstractions.ValidationResult",
        "Net.Code.Pdf.Templating.Assets.DirectoryAssetProvider",
        "Net.Code.Pdf.Templating.Assets.EmbeddedResourceAssetProvider",
        "Net.Code.Pdf.Templating.Assets.IAssetProvider",
        "Net.Code.Pdf.Templating.Assets.InMemoryAssetProvider",
        "Net.Code.Pdf.Templating.DocumentTemplate",
        "Net.Code.Pdf.Templating.DocumentTemplateException",
    ];

    [Fact]
    public void TemplatingLibrary_ExportsOnlyTheDocumentTemplateApi()
    {
        var exported = typeof(DocumentTemplate).Assembly
            .GetExportedTypes()
            .Select(type => type.FullName!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedPublicTypes.Order(StringComparer.Ordinal), exported);
    }
}
