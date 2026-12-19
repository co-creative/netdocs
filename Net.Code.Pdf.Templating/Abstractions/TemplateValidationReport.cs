namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// The CLI's validation result: the errors (none when <see cref="IsValid"/>) and, when the template parsed, its
/// warnings.
/// </summary>
internal sealed record TemplateValidationReport(bool IsValid, IReadOnlyList<string> Errors)
{
    public IReadOnlyList<TemplateWarning> Warnings { get; init; } = [];

    /// <summary>The path of the brand file the template uses, as written in <c>brand:</c>; <see langword="null"/> without one.</summary>
    public string? Brand { get; init; }

    /// <summary>The errors as diagnostics, with ranges and fixes (parse errors) or the line they name.</summary>
    public IReadOnlyList<TemplateDiagnostic> ErrorDiagnostics { get; init; } = [];

    /// <summary>Every error, then every warning, as diagnostics (<c>template validate --format json</c>).</summary>
    public IReadOnlyList<TemplateDiagnostic> Diagnostics =>
        [.. ErrorDiagnostics, .. Warnings.Select(warning => warning.ToDiagnostic())];

    public static TemplateValidationReport From(ValidationResult result, IReadOnlyList<TemplateWarning>? warnings = null) =>
        new(result.IsValid, result.Errors) { Warnings = warnings ?? [] };
}
