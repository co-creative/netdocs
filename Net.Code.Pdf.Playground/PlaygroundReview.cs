using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Net.Code.Pdf.Playground;

/// <summary>
/// A comment pinned to a box on a page of the preview: the page (from 1), the box in points from the top-left corner
/// of the page, the template lines and data paths of the texts inside the box when it was pinned, and the user's text.
/// </summary>
internal sealed record PlaygroundComment(
    int Page,
    double X,
    double Y,
    double Width,
    double Height,
    IReadOnlyList<int> Lines,
    IReadOnlyList<string> DataPaths,
    string Text);

/// <summary>
/// The review's comments as data: JSON for the share link, the preview script and <c>review.json</c>
/// (<c>reviewVersion</c> 1), and the Markdown list "Copy for agent" puts on the clipboard. Written by hand with
/// <see cref="Utf8JsonWriter"/> and read with <see cref="JsonDocument"/>, so trimming can't drop a property.
/// </summary>
internal static class PlaygroundReview
{
    public const int Version = 1;

    private static readonly JsonWriterOptions Indented = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonWriterOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The comments as a compact JSON array (the share link and the preview script).</summary>
    public static string ToJson(IReadOnlyList<PlaygroundComment> comments) =>
        Write(Compact, writer => WriteComments(writer, comments));

    /// <summary>
    /// <c>review.json</c>: <c>{ reviewVersion, template, sample, record, comments: [{ page, box: { x, y, width, height },
    /// lines, dataPaths, text }] }</c>, indented with <c>\n</c> line ends.
    /// </summary>
    public static string ToReviewJson(IReadOnlyList<PlaygroundComment> comments, string template, string? sample, int record) =>
        Write(Indented, writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("reviewVersion", Version);
            writer.WriteString("template", template);
            if (sample is null)
            {
                writer.WriteNull("sample");
            }
            else
            {
                writer.WriteString("sample", sample);
            }

            writer.WriteNumber("record", record);
            writer.WritePropertyName("comments");
            WriteComments(writer, comments);
            writer.WriteEndObject();
        }) + "\n";

    /// <summary>
    /// "Copy for agent": one Markdown list item per comment, naming its page, template lines and data paths, then the
    /// comment's text (further lines of the text indented under the item).
    /// </summary>
    public static string ToMarkdown(IReadOnlyList<PlaygroundComment> comments)
    {
        var markdown = new StringBuilder();
        foreach (var comment in comments)
        {
            markdown.Append("- Page ").Append(comment.Page.ToString(CultureInfo.InvariantCulture));
            markdown.Append(comment.Lines.Count switch
            {
                0 => ", no template line",
                1 => ", template line ",
                _ => ", template lines ",
            });
            markdown.Append(string.Join(", ", comment.Lines.Select(line => line.ToString(CultureInfo.InvariantCulture))));
            if (comment.DataPaths.Count != 0)
            {
                markdown.Append(comment.DataPaths.Count == 1 ? ", data path " : ", data paths ")
                    .Append(string.Join(", ", comment.DataPaths.Select(path => "`" + path + "`")));
            }

            var text = comment.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
            markdown.Append(": ").Append(text.Replace("\n", "\n  ", StringComparison.Ordinal)).Append('\n');
        }

        return markdown.ToString();
    }

    /// <summary>Reads a JSON array of comments; anything that isn't one gives no comments, and bad items are skipped.</summary>
    public static IReadOnlyList<PlaygroundComment> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var comments = new List<PlaygroundComment>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (TryRead(item, out var comment))
                {
                    comments.Add(comment);
                }
            }

            return comments;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>One comment as the preview script sends it (the same shape as in the array).</summary>
    public static PlaygroundComment? ParseOne(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return TryRead(document.RootElement, out var comment) ? comment : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryRead(JsonElement item, out PlaygroundComment comment)
    {
        comment = null!;
        if (item.ValueKind != JsonValueKind.Object ||
            !item.TryGetProperty("page", out var page) || page.ValueKind != JsonValueKind.Number || !page.TryGetInt32(out var pageNumber) || pageNumber < 1 ||
            !item.TryGetProperty("box", out var box) || box.ValueKind != JsonValueKind.Object ||
            !TryNumber(box, "x", out var x) || !TryNumber(box, "y", out var y) ||
            !TryNumber(box, "width", out var width) || !TryNumber(box, "height", out var height))
        {
            return false;
        }

        var lines = item.TryGetProperty("lines", out var linesElement) && linesElement.ValueKind == JsonValueKind.Array
            ? linesElement.EnumerateArray().Where(line => line.ValueKind == JsonValueKind.Number && line.TryGetInt32(out _)).Select(line => line.GetInt32()).ToArray()
            : [];
        var paths = item.TryGetProperty("dataPaths", out var pathsElement) && pathsElement.ValueKind == JsonValueKind.Array
            ? pathsElement.EnumerateArray().Where(path => path.ValueKind == JsonValueKind.String).Select(path => path.GetString()!).ToArray()
            : [];
        var text = item.TryGetProperty("text", out var textElement) && textElement.ValueKind == JsonValueKind.String ? textElement.GetString()! : string.Empty;
        comment = new PlaygroundComment(pageNumber, x, y, width, height, lines, paths, text);
        return true;
    }

    private static bool TryNumber(JsonElement element, string name, out double value)
    {
        value = 0;
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out value) && double.IsFinite(value);
    }

    private static void WriteComments(Utf8JsonWriter writer, IReadOnlyList<PlaygroundComment> comments)
    {
        writer.WriteStartArray();
        foreach (var comment in comments)
        {
            writer.WriteStartObject();
            writer.WriteNumber("page", comment.Page);
            writer.WriteStartObject("box");
            writer.WriteNumber("x", Round(comment.X));
            writer.WriteNumber("y", Round(comment.Y));
            writer.WriteNumber("width", Round(comment.Width));
            writer.WriteNumber("height", Round(comment.Height));
            writer.WriteEndObject();
            writer.WriteStartArray("lines");
            foreach (var line in comment.Lines)
            {
                writer.WriteNumberValue(line);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("dataPaths");
            foreach (var path in comment.DataPaths)
            {
                writer.WriteStringValue(path);
            }

            writer.WriteEndArray();
            writer.WriteString("text", comment.Text);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static double Round(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string Write(JsonWriterOptions options, Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, options))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
