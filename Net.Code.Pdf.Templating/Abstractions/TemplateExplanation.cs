using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// How a template's body was read (<c>template explain</c>): one entry per block, then the warnings; with the brand it
/// uses and every look key in effect (<c>--effective</c>).
/// </summary>
internal sealed record TemplateExplanation(IReadOnlyList<TemplateOutlineEntry> Outline, IReadOnlyList<TemplateWarning> Warnings)
{
    /// <summary>The brand file the template uses, or <see langword="null"/>.</summary>
    public TemplateBrand? Brand { get; init; }

    /// <summary>Every look key in effect with its value and source (<see cref="EffectiveLook"/>).</summary>
    public IReadOnlyList<LookValue> Effective { get; init; } = [];
}
