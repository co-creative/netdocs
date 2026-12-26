namespace Net.Code.Pdf.Templating;

/// <summary>Whether a diagnostic fails parsing (an error) or never does (a warning).</summary>
public enum TemplateDiagnosticSeverity
{
    Error,
    Warning,
}

/// <summary>
/// A template error or warning with its range in the template source and its fixes.
/// </summary>
public sealed record TemplateDiagnostic
{
    internal TemplateDiagnostic(TemplateDiagnosticSeverity severity, string code, int line, string message)
    {
        Severity = severity;
        Code = code;
        Line = line;
        Message = message;
        EndLine = line;
    }

    /// <summary>An error or a warning.</summary>
    public TemplateDiagnosticSeverity Severity { get; init; }

    /// <summary>A warning's code (<c>SETEXT_HEADING</c>, ...), or <c>TEMPLATE</c> for an error.</summary>
    public string Code { get; init; }

    /// <summary>The 1-based line where the range starts.</summary>
    public int Line { get; init; }

    /// <summary>What is wrong, without the template name and line.</summary>
    public string Message { get; init; }

    /// <summary>The code of a template error.</summary>
    public const string ErrorCode = "TEMPLATE";

    /// <summary>The 1-based column (UTF-16 code units) where the range starts.</summary>
    public int Column { get; init; } = 1;

    /// <summary>The 1-based line where the range ends.</summary>
    public int EndLine { get; init; }

    /// <summary>The 1-based column just after the range (exclusive).</summary>
    public int EndColumn { get; init; } = 1;

    /// <summary>The fixes, safe ones first; empty when there is none.</summary>
    public IReadOnlyList<TemplateFix> Fixes { get; init; } = [];
}
