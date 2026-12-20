using System.Text;
using System.Text.Json;
using Microsoft.JSInterop;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.LanguageService;

namespace Net.Code.Pdf.Playground;

/// <summary>
/// What the editors (<c>wwwroot/js/editors.js</c>) call in .NET: completions and diagnostics from the library's
/// language service, and the edited text. Results go to JavaScript as JSON text written here, so publishing with
/// trimming can't drop a property.
/// </summary>
public sealed class EditorBridge
{
    private readonly PlaygroundAssets _assets;
    private readonly Func<string, string, Task> _textChanged;
    private readonly TemplateLanguageService _service;

    internal EditorBridge(PlaygroundAssets assets, Func<string, string, Task> textChanged)
    {
        _assets = assets;
        _textChanged = textChanged;
        _service = new TemplateLanguageService(
            new TemplateOptions { Name = PlaygroundRenderer.TemplateName, Assets = assets },
            assets.Names);
    }

    /// <summary>The editors' text changed (typed, pasted, a snippet).</summary>
    [JSInvokable]
    public Task TextChanged(string template, string data) => _textChanged(template, data);

    /// <summary>
    /// The completions at <paramref name="offset"/> (UTF-16, as CodeMirror counts) of the template, as a JSON array of
    /// <c>{ label, kind, detail, insert, from, to, snippet }</c>, best first. <paramref name="requested"/>: asked for
    /// with Ctrl+Space (CodeMirror's <c>context.explicit</c>), not while typing.
    /// </summary>
    [JSInvokable]
    public string Complete(string template, int offset, string data, bool requested)
    {
        var completions = _service.Complete(template, offset, data, requested);
        return Write(writer =>
        {
            writer.WriteStartArray();
            foreach (var completion in completions)
            {
                writer.WriteStartObject();
                writer.WriteString("label", completion.Label);
                writer.WriteString("kind", completion.Kind.ToString().ToLowerInvariant());
                writer.WriteString("detail", completion.Detail);
                writer.WriteString("insert", completion.Insert);
                writer.WriteNumber("from", completion.From);
                writer.WriteNumber("to", completion.To);
                writer.WriteBoolean("snippet", completion.IsSnippet);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>
    /// The template's and the data's errors and warnings, as a JSON array of
    /// <c>{ target: "template" | "data", line, severity: "error" | "warning", code, message, range, fixes }</c>:
    /// <c>range</c> is <c>{ line, column, endLine, endColumn }</c> (1-based, UTF-16 columns, end exclusive) or null for
    /// the whole line; <c>fixes</c> are <c>{ title, safe, edits: [{ line, column, endLine, endColumn, newText }] }</c>,
    /// offered as quick actions.
    /// </summary>
    [JSInvokable]
    public async Task<string> Diagnose(string template, string data)
    {
        // The template's fonts are fetched first, so a font that is only not here yet isn't reported missing.
        var diagnostics = await _assets.WithFontsAsync(() => _service.Diagnose(template, data));
        return Write(writer =>
        {
            writer.WriteStartArray();
            foreach (var diagnostic in diagnostics)
            {
                writer.WriteStartObject();
                writer.WriteString("target", diagnostic.Target.ToString().ToLowerInvariant());
                writer.WriteNumber("line", diagnostic.Line);
                writer.WriteString("severity", diagnostic.Severity.ToString().ToLowerInvariant());
                writer.WriteString("code", diagnostic.Code);
                writer.WriteString("message", diagnostic.Message);
                if (diagnostic.Range is { } range)
                {
                    writer.WriteStartObject("range");
                    WritePosition(writer, range.Line, range.Column, range.EndLine, range.EndColumn);
                    writer.WriteEndObject();
                }
                else
                {
                    writer.WriteNull("range");
                }

                writer.WriteStartArray("fixes");
                foreach (var fix in diagnostic.Fixes)
                {
                    writer.WriteStartObject();
                    writer.WriteString("title", fix.Title);
                    writer.WriteBoolean("safe", fix.Safe);
                    writer.WriteStartArray("edits");
                    foreach (var edit in fix.Edits)
                    {
                        writer.WriteStartObject();
                        WritePosition(writer, edit.Line, edit.Column, edit.EndLine, edit.EndColumn);
                        writer.WriteString("newText", edit.NewText);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    private static void WritePosition(Utf8JsonWriter writer, int line, int column, int endLine, int endColumn)
    {
        writer.WriteNumber("line", line);
        writer.WriteNumber("column", column);
        writer.WriteNumber("endLine", endLine);
        writer.WriteNumber("endColumn", endColumn);
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
