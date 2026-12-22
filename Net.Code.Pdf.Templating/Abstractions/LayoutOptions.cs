using System.Text.Json;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The input of <c>template layout</c>: a template, the data payload and the record to lay out, counted from 1; or with
/// <see cref="Case"/> the name of an edge case, whose base is the payload's first record when there is one.
/// </summary>
internal sealed record LayoutOptions(
    string TemplateContent,
    string? TemplateName,
    JsonElement? Records,
    int Record = 1,
    PdfConformance? Conformance = null,
    string? AssetRoot = null,
    string? Case = null);
