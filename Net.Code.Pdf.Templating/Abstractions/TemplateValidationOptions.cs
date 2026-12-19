using System.Text.Json;
namespace Net.Code.Pdf.Templating.Abstractions;

internal sealed record TemplateValidationOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement? Records = null,
    PdfConformance? Conformance = null,
    string? AssetRoot = null,
    PdfAccessibility? Accessibility = null);
