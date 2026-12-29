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
        "Net.Code.Pdf.Templating.AttachmentRelationship",
        "Net.Code.Pdf.Templating.CheckFailure",
        "Net.Code.Pdf.Templating.CheckKind",
        "Net.Code.Pdf.Templating.CheckOutcome",
        "Net.Code.Pdf.Templating.CheckReport",
        "Net.Code.Pdf.Templating.CheckResult",
        "Net.Code.Pdf.Templating.EdgeCaseOptions",
        "Net.Code.Pdf.Templating.LayoutBlockKind",
        "Net.Code.Pdf.Templating.LayoutBox",
        "Net.Code.Pdf.Templating.LayoutEvent",
        "Net.Code.Pdf.Templating.LayoutEventType",
        "Net.Code.Pdf.Templating.LayoutReport",
        "Net.Code.Pdf.Templating.LayoutReportBlock",
        "Net.Code.Pdf.Templating.LayoutReportPage",
        "Net.Code.Pdf.Templating.LayoutTextRun",
        "Net.Code.Pdf.Templating.MergeSettings",
        "Net.Code.Pdf.Templating.PageBreakCause",
        "Net.Code.Pdf.Templating.PdfAccessibility",
        "Net.Code.Pdf.Templating.PdfAttachment",
        "Net.Code.Pdf.Templating.PdfConformance",
        "Net.Code.Pdf.Templating.RenderedDocument",
        "Net.Code.Pdf.Templating.RenderSettings",
        "Net.Code.Pdf.Templating.SourceSegment",
        "Net.Code.Pdf.Templating.TemplateDiagnostic",
        "Net.Code.Pdf.Templating.TemplateDiagnosticSeverity",
        "Net.Code.Pdf.Templating.TemplateFix",
        "Net.Code.Pdf.Templating.TemplateOptions",
        "Net.Code.Pdf.Templating.TemplateWarning",
        "Net.Code.Pdf.Templating.TextEdit",
        "Net.Code.Pdf.Templating.ValidationResult",
        "Net.Code.Pdf.Templating.DirectoryAssetProvider",
        "Net.Code.Pdf.Templating.EmbeddedResourceAssetProvider",
        "Net.Code.Pdf.Templating.IAssetProvider",
        "Net.Code.Pdf.Templating.InMemoryAssetProvider",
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
