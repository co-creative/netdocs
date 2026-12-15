using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>How a template's body was read (<c>template explain</c>): one entry per block, then the warnings.</summary>
internal sealed record TemplateExplanation(IReadOnlyList<TemplateOutlineEntry> Outline, IReadOnlyList<TemplateWarning> Warnings);
