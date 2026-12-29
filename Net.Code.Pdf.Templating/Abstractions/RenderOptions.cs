using System.Text.Json;
namespace Net.Code.Pdf.Templating;

internal sealed record RenderOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement Records,
    string OutputPath,
    string? NamePattern = null,
    bool Force = false,
    PdfConformance? Conformance = null,
    string? AssetRoot = null,
    string? ReportPath = null,
    bool Check = false,
    bool? Tagged = null,
    PdfAccessibility? Accessibility = null,
    MergeSettings? Merge = null);
