using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating;

/// <summary>
/// A template that can't be parsed, a record that doesn't bind, a document that fails validation or an asset that
/// can't be read. The message names the template, the line and (for record errors) the record; the same
/// information is available in <see cref="TemplateName"/>, <see cref="Line"/> and <see cref="Record"/>.
/// </summary>
public sealed class DocumentTemplateException : Exception
{
    public DocumentTemplateException()
        : this("The document template failed.")
    {
    }

    public DocumentTemplateException(string message)
        : this(message, innerException: null)
    {
    }

    public DocumentTemplateException(string message, Exception? innerException)
        : base(message, innerException)
    {
        Errors = [message];
    }

    internal DocumentTemplateException(
        string message,
        string? templateName,
        int? line,
        string? record,
        IReadOnlyList<string>? errors = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        TemplateName = templateName;
        Line = line;
        Record = record;
        Errors = errors ?? [message];
    }

    /// <summary>The template's name (<see cref="Abstractions.TemplateOptions.Name"/> or its file or resource name).</summary>
    public string? TemplateName { get; }

    /// <summary>The template line the error applies to, when there is one.</summary>
    public int? Line { get; }

    /// <summary>
    /// The record the error applies to: its 1-based index (<c>"2"</c>) or the caller's identifier
    /// (<see cref="Abstractions.RenderSettings.RecordId"/>); <see langword="null"/> for template errors.
    /// </summary>
    public string? Record { get; }

    /// <summary>Every error found, each with its own location; a single error repeats the message.</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>
    /// The first of <see cref="Diagnostics"/>: the error with its range in the template source and its fixes;
    /// <see langword="null"/> when the error isn't about the template text (a record, a render setting).
    /// </summary>
    public TemplateDiagnostic? Diagnostic => Diagnostics.Count == 0 ? null : Diagnostics[0];

    /// <summary>
    /// For a template that fails to parse: every error of <see cref="Errors"/>, with its range in the template source
    /// and its fixes. Empty for errors that aren't about the template text.
    /// </summary>
    public IReadOnlyList<TemplateDiagnostic> Diagnostics { get; internal set; } = [];
}
