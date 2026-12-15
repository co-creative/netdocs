namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The CLI's validation result: the errors (none when <see cref="IsValid"/>) and, when the template parsed, its
/// warnings.
/// </summary>
internal sealed record TemplateValidationReport(bool IsValid, IReadOnlyList<string> Errors)
{
    public IReadOnlyList<TemplateWarning> Warnings { get; init; } = [];

    public static TemplateValidationReport From(ValidationResult result, IReadOnlyList<TemplateWarning>? warnings = null) =>
        new(result.IsValid, result.Errors) { Warnings = warnings ?? [] };
}
