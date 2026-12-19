using System.Text.Json;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>The input of <c>template layout</c>: a template, the data payload and the record to lay out.</summary>
internal sealed record LayoutOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement Records,
    int Index = 0,
    PdfConformance? Conformance = null,
    string? AssetRoot = null);
