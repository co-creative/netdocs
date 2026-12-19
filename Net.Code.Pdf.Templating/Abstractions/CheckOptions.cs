using System.Text.Json;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The input of <c>template check</c>: a template and the data payload whose records are checked. With
/// <paramref name="Cases"/>, the records checked are the template's edge cases, with the payload's first record (when
/// there is a payload) as the base, and a case that doesn't bind is reported, not thrown.
/// </summary>
internal sealed record CheckOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement? Records,
    PdfConformance? Conformance = null,
    string? AssetRoot = null,
    bool Cases = false);
