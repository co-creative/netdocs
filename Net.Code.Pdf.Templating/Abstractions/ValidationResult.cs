namespace Net.Code.Pdf.Templating;

/// <summary>What <see cref="DocumentTemplate.Validate"/> found in the sample records and render settings.</summary>
public sealed record ValidationResult
{
    internal ValidationResult(IReadOnlyList<string> errors, IReadOnlyList<TemplateDiagnostic> diagnostics)
    {
        Errors = errors;
        Diagnostics = diagnostics;
    }

    /// <summary>Whether there are no errors.</summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>Every error, each naming the template, the line and the record it applies to.</summary>
    public IReadOnlyList<string> Errors { get; init; }

    /// <summary>
    /// The errors of <see cref="Errors"/>, in the same order, with their template line (0 when an error has none) as a
    /// number; the message names the record.
    /// </summary>
    public IReadOnlyList<TemplateDiagnostic> Diagnostics { get; init; }
}
