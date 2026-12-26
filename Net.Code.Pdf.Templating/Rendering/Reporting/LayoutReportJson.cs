using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Net.Code.Pdf.Templating.Rendering.Reporting;

/// <summary>
/// Writes a <see cref="LayoutReport"/> as JSON by hand over <see cref="Utf8JsonWriter"/>: a fixed order of properties
/// and items, camelCase names, numbers rounded to two decimals, indented with <c>\n</c> line ends whatever the OS. No
/// reflection, so it trims and runs in WebAssembly. The shape is documented in <c>docs/templating/layout-report.md</c>;
/// <see cref="LayoutReport.JsonVersion"/> rises with every breaking change.
/// </summary>
internal static class LayoutReportJson
{
    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        // Names and text as they are (é, not \u00E9): the report is a file to read, never embedded in HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Write(LayoutReport report) => System.Text.Encoding.UTF8.GetString(WriteUtf8(report));

    public static byte[] WriteUtf8(LayoutReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options))
        {
            WriteReport(writer, report);
        }

        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }

    private static void WriteReport(Utf8JsonWriter writer, LayoutReport report)
    {
        writer.WriteStartObject();
        writer.WriteNumber("reportVersion", LayoutReport.JsonVersion);
        writer.WriteString("template", report.Template);
        writer.WriteString("record", report.Record);
        writer.WriteStartObject("pageSize");
        WriteNumber(writer, "width", report.PageWidth);
        WriteNumber(writer, "height", report.PageHeight);
        writer.WriteEndObject();

        writer.WriteStartArray("pages");
        foreach (var page in report.Pages)
        {
            writer.WriteStartObject();
            writer.WriteNumber("number", page.Number);
            writer.WriteStartArray("blocks");
            foreach (var block in page.Blocks)
            {
                WriteBlock(writer, block);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("events");
        foreach (var layoutEvent in report.Events)
        {
            WriteEvent(writer, layoutEvent);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteBlock(Utf8JsonWriter writer, LayoutReportBlock block)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", KindName(block.Kind));
        WriteNullableNumber(writer, "line", block.Line);
        if (block.Kind == LayoutBlockKind.TableRow)
        {
            WriteNullableNumber(writer, "row", block.Row);
        }

        WriteBox(writer, "box", block.Box);
        writer.WriteString("text", block.Text);
        writer.WriteStartArray("dataPaths");
        foreach (var path in block.DataPaths)
        {
            writer.WriteStringValue(path);
        }

        writer.WriteEndArray();
        writer.WriteStartArray("runs");
        foreach (var run in block.Runs)
        {
            writer.WriteStartObject();
            writer.WriteString("text", run.Text);
            WriteBox(writer, "box", run.Box);
            WriteNumber(writer, "fontSize", run.FontSize);
            writer.WriteBoolean("bold", run.Bold);
            writer.WriteBoolean("italic", run.Italic);
            writer.WriteBoolean("code", run.Code);
            writer.WriteStartArray("segments");
            foreach (var segment in run.Segments)
            {
                writer.WriteStartObject();
                writer.WriteNumber("offset", segment.Offset);
                writer.WriteNumber("length", segment.Length);
                writer.WriteString("dataPath", segment.DataPath);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteEvent(Utf8JsonWriter writer, LayoutEvent layoutEvent)
    {
        writer.WriteStartObject();
        writer.WriteString("type", EventName(layoutEvent.Type));
        writer.WriteNumber("page", layoutEvent.Page);
        WriteNullableNumber(writer, "line", layoutEvent.Line);
        if (layoutEvent.Box is { } box)
        {
            WriteBox(writer, "box", box);
        }
        else
        {
            writer.WriteNull("box");
        }

        writer.WriteString("dataPath", layoutEvent.DataPath);
        if (layoutEvent.Type == LayoutEventType.PageBreak)
        {
            writer.WriteString("cause", layoutEvent.Cause is { } cause ? CauseName(cause) : null);
        }

        writer.WriteString("message", layoutEvent.Message);
        writer.WriteEndObject();
    }

    private static void WriteBox(Utf8JsonWriter writer, string name, LayoutBox box)
    {
        writer.WriteStartObject(name);
        WriteNumber(writer, "x", box.X);
        WriteNumber(writer, "y", box.Y);
        WriteNumber(writer, "width", box.Width);
        WriteNumber(writer, "height", box.Height);
        writer.WriteEndObject();
    }

    private static void WriteNullableNumber(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    /// <summary>A length in points, rounded to two decimals (half away from zero), without trailing zeros.</summary>
    internal static void WriteNumber(Utf8JsonWriter writer, string name, double value)
    {
        writer.WritePropertyName(name);
        writer.WriteRawValue(FormatNumber(value), skipInputValidation: true);
    }

    internal static string FormatNumber(double value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        var text = rounded.ToString("0.##", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    public static string KindName(LayoutBlockKind kind) => kind switch
    {
        LayoutBlockKind.Heading => "heading",
        LayoutBlockKind.Paragraph => "paragraph",
        LayoutBlockKind.ListItem => "listItem",
        LayoutBlockKind.Quote => "quote",
        LayoutBlockKind.Code => "code",
        LayoutBlockKind.Table => "table",
        LayoutBlockKind.TableRow => "tableRow",
        LayoutBlockKind.Image => "image",
        LayoutBlockKind.Caption => "caption",
        LayoutBlockKind.Divider => "divider",
        LayoutBlockKind.Header => "header",
        LayoutBlockKind.Footer => "footer",
        LayoutBlockKind.TableOfContents => "tableOfContents",
        LayoutBlockKind.Footnote => "footnote",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    public static string EventName(LayoutEventType type) => type switch
    {
        LayoutEventType.Overflow => "OVERFLOW",
        LayoutEventType.PageBreak => "PAGE_BREAK",
        LayoutEventType.HeaderRepeated => "HEADER_REPEATED",
        LayoutEventType.Widow => "WIDOW",
        LayoutEventType.Orphan => "ORPHAN",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    public static string CauseName(PageBreakCause cause) => cause switch
    {
        PageBreakCause.Content => "content",
        PageBreakCause.Explicit => "explicit",
        PageBreakCause.KeepWithNext => "keepWithNext",
        _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, null)
    };
}
