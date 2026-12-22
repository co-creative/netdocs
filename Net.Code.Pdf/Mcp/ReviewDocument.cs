using System.Globalization;
using System.Text.Json;

namespace Net.Code.Pdf.Mcp;

/// <summary>A comment of a review: its page (from 1), box in points, template lines, data paths and text.</summary>
internal sealed record ReviewComment(
    int Page,
    double X,
    double Y,
    double Width,
    double Height,
    IReadOnlyList<int> Lines,
    IReadOnlyList<string> DataPaths,
    string Text);

/// <summary>
/// A playground review (<c>review.json</c>, <c>reviewVersion</c> 1). Reading is strict, unlike the playground's own
/// reader for share links: a comment that can't be read is an error naming its field, so an agent never works
/// through a list with comments missing. Unknown fields are ignored.
/// </summary>
internal sealed record ReviewDocument(string Template, string? Sample, int Record, IReadOnlyList<ReviewComment> Comments)
{
    public const int Version = 1;

    /// <summary>A review with one comment, for the tool's description.</summary>
    public const string Example =
        """{"reviewVersion":1,"template":"invoice.md","sample":null,"record":1,"comments":[{"page":1,"box":{"x":56,"y":85,"width":480,"height":12},"lines":[45],"dataPaths":["customer.name"],"text":"Make the name bold"}]}""";

    public static ReviewDocument Read(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            throw new ToolArgumentException($"The review must be a JSON object (review.json), not {json.ValueKind}.");
        }

        var version = Integer(json, "reviewVersion", string.Empty);
        if (version != Version)
        {
            throw new ToolArgumentException(string.Create(
                CultureInfo.InvariantCulture, $"The review's 'reviewVersion' is {version}; this version of netpdf reads {Version}."));
        }

        RequireFields(json);
        var sample = Field(json, "sample", string.Empty);
        return new ReviewDocument(
            Text(json, "template", string.Empty),
            sample.ValueKind == JsonValueKind.Null ? null : Text(json, "sample", string.Empty),
            Integer(json, "record", string.Empty),
            [.. Items(json, "comments", string.Empty).Select(item => ReadComment(item.Value, item.Path))]);
    }

    // All missing fields in one error, so they can be added at once.
    private static void RequireFields(JsonElement review)
    {
        var missing = Missing(review, string.Empty, "template", "sample", "record", "comments").ToList();
        if (review.TryGetProperty("comments", out var comments) && comments.ValueKind == JsonValueKind.Array)
        {
            foreach (var (comment, path) in Items(review, "comments", string.Empty))
            {
                missing.AddRange(Missing(comment, path + ".", "page", "box", "lines", "dataPaths", "text"));
                if (comment.ValueKind == JsonValueKind.Object && comment.TryGetProperty("box", out var box))
                {
                    missing.AddRange(Missing(box, path + ".box.", "x", "y", "width", "height"));
                }
            }
        }

        if (missing.Count != 0)
        {
            throw new ToolArgumentException($"The review has no {string.Join(", ", missing.Select(name => $"'{name}'"))}.");
        }

        static IEnumerable<string> Missing(JsonElement parent, string prefix, params string[] names) =>
            parent.ValueKind != JsonValueKind.Object ? [] : names.Where(name => !parent.TryGetProperty(name, out _)).Select(name => prefix + name);
    }

    private static ReviewComment ReadComment(JsonElement comment, string path)
    {
        if (comment.ValueKind != JsonValueKind.Object)
        {
            throw Wrong(path, "an object");
        }

        var prefix = path + ".";
        var page = Integer(comment, "page", prefix);
        var box = Field(comment, "box", prefix);
        if (box.ValueKind != JsonValueKind.Object)
        {
            throw Wrong(prefix + "box", "an object");
        }

        var boxPrefix = prefix + "box.";
        return new ReviewComment(
            page,
            Number(box, "x", boxPrefix),
            Number(box, "y", boxPrefix),
            Number(box, "width", boxPrefix),
            Number(box, "height", boxPrefix),
            [.. Items(comment, "lines", prefix).Select(line => Integer(line.Value, line.Path))],
            [.. Items(comment, "dataPaths", prefix).Select(item => Text(item.Value, item.Path))],
            Text(comment, "text", prefix));
    }

    private static JsonElement Field(JsonElement parent, string name, string prefix) =>
        parent.TryGetProperty(name, out var value)
            ? value
            : throw new ToolArgumentException($"The review has no '{prefix}{name}'.");

    private static IEnumerable<(JsonElement Value, string Path)> Items(JsonElement parent, string name, string prefix)
    {
        var array = Field(parent, name, prefix);
        return array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().Select((item, index) => (item, string.Create(CultureInfo.InvariantCulture, $"{prefix}{name}[{index}]")))
            : throw Wrong(prefix + name, "an array");
    }

    private static int Integer(JsonElement parent, string name, string prefix) => Integer(Field(parent, name, prefix), prefix + name);

    // Every integer of a review (version, record, page, line) counts from 1.
    private static int Integer(JsonElement value, string path) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 1
            ? number
            : throw Wrong(path, "an integer from 1");

    private static double Number(JsonElement parent, string name, string prefix)
    {
        var value = Field(parent, name, prefix);
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : throw Wrong(prefix + name, "a number");
    }

    private static string Text(JsonElement parent, string name, string prefix) => Text(Field(parent, name, prefix), prefix + name);

    private static string Text(JsonElement value, string path) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Wrong(path, "a string");

    private static ToolArgumentException Wrong(string path, string expected) =>
        new($"The review's '{path}' must be {expected}.");
}
