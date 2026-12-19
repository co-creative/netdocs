using System.Text.Encodings.Web;
using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating.Diagnostics;

/// <summary>
/// Writes diagnostics as JSON by hand over <see cref="Utf8JsonWriter"/> (<c>template validate --format json</c>, and
/// agent tools): a fixed order of properties, camelCase names, indented with <c>\n</c> line ends whatever the OS. The
/// shape is documented in <c>docs/CLI.md</c>; <see cref="Version"/> rises with every breaking change.
/// </summary>
internal static class TemplateDiagnosticsJson
{
    /// <summary>The version of the JSON shape.</summary>
    public const int Version = 1;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// <c>{ diagnosticsVersion, template, valid, diagnostics: [...] }</c>; a diagnostic without a place in the
    /// template (line 0) has <c>"range": null</c>.
    /// </summary>
    public static string Write(string template, bool valid, IReadOnlyList<TemplateDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(diagnostics);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("diagnosticsVersion", Version);
            writer.WriteString("template", template);
            writer.WriteBoolean("valid", valid);
            writer.WriteStartArray("diagnostics");
            foreach (var diagnostic in diagnostics)
            {
                WriteDiagnostic(writer, diagnostic);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteDiagnostic(Utf8JsonWriter writer, TemplateDiagnostic diagnostic)
    {
        writer.WriteStartObject();
        writer.WriteString("severity", diagnostic.Severity == TemplateDiagnosticSeverity.Error ? "error" : "warning");
        writer.WriteString("code", diagnostic.Code);
        writer.WriteString("message", diagnostic.Message);
        if (diagnostic.Line < 1)
        {
            writer.WriteNull("range");
        }
        else
        {
            WriteRange(writer, diagnostic.Line, diagnostic.Column, diagnostic.EndLine, diagnostic.EndColumn);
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
                WriteRange(writer, edit.Line, edit.Column, edit.EndLine, edit.EndColumn);
                writer.WriteString("newText", edit.NewText);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteRange(Utf8JsonWriter writer, int line, int column, int endLine, int endColumn)
    {
        writer.WriteStartObject("range");
        writer.WriteNumber("line", line);
        writer.WriteNumber("column", column);
        writer.WriteNumber("endLine", endLine);
        writer.WriteNumber("endColumn", endColumn);
        writer.WriteEndObject();
    }
}
