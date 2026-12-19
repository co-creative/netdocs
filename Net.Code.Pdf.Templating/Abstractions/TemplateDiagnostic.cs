namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>Whether a diagnostic fails parsing (an error) or never does (a warning).</summary>
public enum TemplateDiagnosticSeverity
{
    Error,
    Warning,
}

/// <summary>
/// A template error or warning with its range in the template source and its fixes.
/// </summary>
/// <param name="Severity">An error or a warning.</param>
/// <param name="Code">A warning's code (<c>SETEXT_HEADING</c>, ...), or <c>TEMPLATE</c> for an error.</param>
/// <param name="Line">The 1-based line where the range starts.</param>
/// <param name="Message">What is wrong, without the template name and line.</param>
public sealed record TemplateDiagnostic(TemplateDiagnosticSeverity Severity, string Code, int Line, string Message)
{
    /// <summary>The code of a template error.</summary>
    public const string ErrorCode = "TEMPLATE";

    /// <summary>The 1-based column (UTF-16 code units) where the range starts.</summary>
    public int Column { get; init; } = 1;

    /// <summary>The 1-based line where the range ends.</summary>
    public int EndLine { get; init; } = Line;

    /// <summary>The 1-based column just after the range (exclusive).</summary>
    public int EndColumn { get; init; } = 1;

    /// <summary>The fixes, safe ones first; empty when there is none.</summary>
    public IReadOnlyList<TemplateFix> Fixes { get; init; } = [];
}
