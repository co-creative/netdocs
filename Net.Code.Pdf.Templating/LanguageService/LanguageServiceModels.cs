using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Diagnostics;

namespace Net.Code.Pdf.Templating.LanguageService;

/// <summary>Which text a diagnostic is about: the template or the JSON data.</summary>
internal enum DiagnosticTarget
{
    Template,
    Data,
}

/// <summary>How bad a diagnostic is: an error fails parsing or rendering, a warning never does.</summary>
internal enum DiagnosticSeverity
{
    Error,
    Warning,
}

/// <summary>
/// An error or warning at a 1-based <paramref name="Line"/> of the template or the data. <paramref name="Code"/> is a
/// warning's code (<c>SETEXT_HEADING</c>, ...), or <c>TEMPLATE</c> (a template error), <c>JSON</c> (data that isn't
/// JSON or not records) or <c>DATA</c> (a record that doesn't match the template's <c>data:</c> declaration).
/// </summary>
internal sealed record EditorDiagnostic(DiagnosticTarget Target, int Line, DiagnosticSeverity Severity, string Code, string Message)
{
    /// <summary>The exact range in the template, when known; without it the editor marks the whole line.</summary>
    public SourceRange? Range { get; init; }

    /// <summary>The fixes the editor offers as quick actions.</summary>
    public IReadOnlyList<TemplateFix> Fixes { get; init; } = [];

    /// <summary>A template diagnostic for the editor.</summary>
    public static EditorDiagnostic From(TemplateDiagnostic diagnostic) =>
        new(
            DiagnosticTarget.Template,
            diagnostic.Line,
            diagnostic.Severity == TemplateDiagnosticSeverity.Error ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
            diagnostic.Code,
            diagnostic.Message)
        {
            Range = new SourceRange(diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn),
            Fixes = diagnostic.Fixes,
        };

    public const string TemplateError = "TEMPLATE";
    public const string JsonError = "JSON";
    public const string DataError = "DATA";
}

/// <summary>What a completion inserts: a front matter key or value, a directive, an attribute, a field, a filter, ...</summary>
internal enum CompletionKind
{
    Key,
    Value,
    Directive,
    Attribute,
    Field,
    Filter,
    Argument,
    Snippet,
}

/// <summary>
/// A completion: <paramref name="Label"/> as listed, <paramref name="Insert"/> replacing the text from
/// <paramref name="From"/> to <paramref name="To"/> (offsets in the template text). A snippet's insert text has
/// <c>${1:placeholder}</c> stops, filled in turn with Tab.
/// </summary>
internal sealed record TemplateCompletion(string Label, CompletionKind Kind, string? Detail, string Insert, int From, int To)
{
    public bool IsSnippet => Kind == CompletionKind.Snippet;
}

/// <summary>Where a snippet belongs: in the body, or in the front matter.</summary>
internal enum SnippetPlacement
{
    Body,
    FrontMatter,
}

/// <summary>
/// A piece of template to insert: <paramref name="Label"/> in the Insert menu and the completion list,
/// <paramref name="Text"/> with <c>${1:placeholder}</c> stops selected in turn by Tab.
/// </summary>
internal sealed record TemplateSnippet(string Name, string Label, string Description, SnippetPlacement Placement, string Text);
