using System.Text.Json;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>The input of <c>template check</c>: a template and the data payload whose records are checked.</summary>
internal sealed record CheckOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement Records,
    PdfConformance? Conformance = null,
    string? AssetRoot = null);
