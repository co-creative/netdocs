namespace Net.Code.Pdf.Templating;

/// <summary>
/// Text in a template that parses but probably doesn't mean what it looks like, such as a <c>---</c> line under text
/// (a heading, not a divider). A warning never fails parsing or rendering.
/// </summary>
public sealed record TemplateWarning
{
    internal TemplateWarning(string code, int line, string message)
    {
        Code = code;
        Line = line;
        Message = message;
        EndLine = line;
    }

    /// <summary>
    /// A stable code: <c>SETEXT_HEADING</c>, <c>ORDERED_LIST_START</c>, <c>INDENTED_CODE</c>, <c>UNDEFINED_REFERENCE</c>,
    /// <c>COLLAPSED_BLANK_LINES</c> or <c>BRAND_OVERRIDE</c>. Codes don't change; messages may improve.
    /// </summary>
    public string Code { get; init; }

    /// <summary>The 1-based template line the warning is about (where its range starts).</summary>
    public int Line { get; init; }

    /// <summary>What was read, and what to write instead.</summary>
    public string Message { get; init; }

    /// <summary>The 1-based column (UTF-16 code units) where the warning's range starts.</summary>
    public int Column { get; init; } = 1;

    /// <summary>The 1-based line where the warning's range ends.</summary>
    public int EndLine { get; init; }

    /// <summary>The 1-based column just after the warning's range (exclusive).</summary>
    public int EndColumn { get; init; } = 1;

    /// <summary>
    /// The ways to resolve the warning; every one is unsafe (<see cref="TemplateFix.Safe"/> is false): a warning means
    /// the author probably meant something else, so a person or agent chooses.
    /// </summary>
    public IReadOnlyList<TemplateFix> Fixes { get; init; } = [];

    /// <summary>The warning as <c>line 12: SETEXT_HEADING message</c>.</summary>
    public override string ToString() => $"line {Line}: {Code} {Message}";

    /// <summary>The warning as a <see cref="TemplateDiagnostic"/>.</summary>
    public TemplateDiagnostic ToDiagnostic() =>
        new(TemplateDiagnosticSeverity.Warning, Code, Line, Message)
        {
            Column = Column,
            EndLine = EndLine,
            EndColumn = EndColumn,
            Fixes = Fixes,
        };
}
