namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// Text in a template that parses but probably doesn't mean what it looks like, such as a <c>---</c> line under text
/// (a heading, not a divider). A warning never fails parsing or rendering.
/// </summary>
/// <param name="Code">
/// A stable code: <c>SETEXT_HEADING</c>, <c>ORDERED_LIST_START</c>, <c>INDENTED_CODE</c>, <c>UNDEFINED_REFERENCE</c>
/// or <c>COLLAPSED_BLANK_LINES</c>. Codes don't change; messages may improve.
/// </param>
/// <param name="Line">The 1-based template line the warning is about.</param>
/// <param name="Message">What was read, and what to write instead.</param>
public sealed record TemplateWarning(string Code, int Line, string Message)
{
    /// <summary>The warning as <c>line 12: SETEXT_HEADING message</c>.</summary>
    public override string ToString() => $"line {Line}: {Code} {Message}";
}
