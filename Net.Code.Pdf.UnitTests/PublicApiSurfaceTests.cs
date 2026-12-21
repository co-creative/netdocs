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
        "Net.Code.Pdf.Templating.Abstractions.CheckFailure",
        "Net.Code.Pdf.Templating.Abstractions.CheckKind",
        "Net.Code.Pdf.Templating.Abstractions.CheckOutcome",
        "Net.Code.Pdf.Templating.Abstractions.CheckReport",
        "Net.Code.Pdf.Templating.Abstractions.CheckResult",
        "Net.Code.Pdf.Templating.Abstractions.EdgeCaseOptions",
        "Net.Code.Pdf.Templating.Abstractions.LayoutBlockKind",
        "Net.Code.Pdf.Templating.Abstractions.LayoutBox",
        "Net.Code.Pdf.Templating.Abstractions.LayoutEvent",
        "Net.Code.Pdf.Templating.Abstractions.LayoutEventType",
        "Net.Code.Pdf.Templating.Abstractions.LayoutReport",
        "Net.Code.Pdf.Templating.Abstractions.LayoutReportBlock",
        "Net.Code.Pdf.Templating.Abstractions.LayoutReportPage",
        "Net.Code.Pdf.Templating.Abstractions.LayoutTextRun",
        "Net.Code.Pdf.Templating.Abstractions.PageBreakCause",
        "Net.Code.Pdf.Templating.Abstractions.PdfAccessibility",
        "Net.Code.Pdf.Templating.Abstractions.PdfAttachment",
        "Net.Code.Pdf.Templating.Abstractions.PdfConformance",
        "Net.Code.Pdf.Templating.Abstractions.RenderedDocument",
        "Net.Code.Pdf.Templating.Abstractions.RenderSettings",
        "Net.Code.Pdf.Templating.Abstractions.SourceSegment",
        "Net.Code.Pdf.Templating.Abstractions.TemplateDiagnostic",
        "Net.Code.Pdf.Templating.Abstractions.TemplateDiagnosticSeverity",
        "Net.Code.Pdf.Templating.Abstractions.TemplateFix",
        "Net.Code.Pdf.Templating.Abstractions.TemplateOptions",
        "Net.Code.Pdf.Templating.Abstractions.TemplateWarning",
        "Net.Code.Pdf.Templating.Abstractions.TextEdit",
        "Net.Code.Pdf.Templating.Abstractions.ValidationResult",
        "Net.Code.Pdf.Templating.Assets.DirectoryAssetProvider",
        "Net.Code.Pdf.Templating.Assets.EmbeddedResourceAssetProvider",
        "Net.Code.Pdf.Templating.Assets.IAssetProvider",
        "Net.Code.Pdf.Templating.Assets.InMemoryAssetProvider",
        "Net.Code.Pdf.Templating.DocumentTemplate",
        "Net.Code.Pdf.Templating.DocumentTemplateException",
    ];

    [Test]
    public async Task TemplatingLibrary_ExportsOnlyTheDocumentTemplateApi()
    {
        var exported = typeof(DocumentTemplate).Assembly
            .GetExportedTypes()
            .Select(type => type.FullName!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(exported).IsEquivalentTo(ExpectedPublicTypes.Order(StringComparer.Ordinal), CollectionOrdering.Matching);
    }
}
