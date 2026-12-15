using System.Text;
using System.Text.Json;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Writes a data shape as JSON Schema (draft 2020-12): an object with its <c>properties</c> in shape order and the
/// <c>required</c> fields; optional fields are left out of <c>required</c> and also accept <c>null</c>. A required
/// <c>any</c> field, and an item of an array, is any value but <c>null</c> (<c>{"not": {"type": "null"}}</c>), as the
/// record check accepts; an optional <c>any</c> field is <c>{}</c>. Other properties are allowed (no
/// <c>additionalProperties</c>). The text is the same on every OS (<c>\n</c> line ends).
/// </summary>
internal static class DataSchemaWriter
{
    public const string SchemaUri = "https://json-schema.org/draft/2020-12/schema";

    /// <summary>
    /// The schema of one record or, with <paramref name="array"/>, of a JSON array of records (the CLI's data file).
    /// </summary>
    public static string Write(DataShape shape, bool array)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", SchemaUri);
            if (array)
            {
                writer.WriteString("type", "array");
                writer.WriteStartObject("items");
                WriteObjectBody(writer, shape.Fields);
                writer.WriteEndObject();
            }
            else
            {
                WriteObjectBody(writer, shape.Fields);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteObjectBody(Utf8JsonWriter writer, IReadOnlyList<DataField> fields)
    {
        writer.WriteString("type", "object");
        WriteProperties(writer, fields);
    }

    private static void WriteField(Utf8JsonWriter writer, DataField field)
    {
        switch (field.Kind)
        {
            case DataFieldKind.Object:
                WriteType(writer, "object", field.Optional);
                WriteProperties(writer, field.Children);
                return;
            case DataFieldKind.Array:
                WriteType(writer, "array", field.Optional);
                writer.WriteStartObject("items");
                if (field.ItemKind == DataFieldKind.Object)
                {
                    writer.WriteString("type", "object");
                    WriteProperties(writer, field.Children);
                }
                else
                {
                    WriteValue(writer, field.ItemKind ?? DataFieldKind.Any, optional: false);
                }

                writer.WriteEndObject();
                return;
            default:
                WriteValue(writer, field.Kind, field.Optional);
                return;
        }
    }

    private static void WriteProperties(Utf8JsonWriter writer, IReadOnlyList<DataField> fields)
    {
        writer.WriteStartObject("properties");
        foreach (var field in fields)
        {
            writer.WriteStartObject(field.Name);
            WriteField(writer, field);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();

        var required = fields.Where(field => !field.Optional).ToList();
        if (required.Count != 0)
        {
            writer.WriteStartArray("required");
            foreach (var field in required)
            {
                writer.WriteStringValue(field.Name);
            }

            writer.WriteEndArray();
        }
    }

    private static void WriteValue(Utf8JsonWriter writer, DataFieldKind kind, bool optional)
    {
        switch (kind)
        {
            case DataFieldKind.Any:
                if (!optional)
                {
                    writer.WriteStartObject("not");
                    writer.WriteString("type", "null");
                    writer.WriteEndObject();
                }

                return;
            case DataFieldKind.Date:
                WriteType(writer, "string", optional);
                writer.WriteString("format", "date");
                return;
            case DataFieldKind.DateTime:
                WriteType(writer, "string", optional);
                writer.WriteString("format", "date-time");
                return;
            default:
                WriteType(writer, kind.ToString().ToLowerInvariant(), optional);
                return;
        }
    }

    private static void WriteType(Utf8JsonWriter writer, string type, bool optional)
    {
        if (!optional)
        {
            writer.WriteString("type", type);
            return;
        }

        writer.WriteStartArray("type");
        writer.WriteStringValue(type);
        writer.WriteStringValue("null");
        writer.WriteEndArray();
    }
}
