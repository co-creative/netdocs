using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Net.Code.Pdf.Templating.LanguageService;

/// <summary>
/// The 1-based line of every value in a JSON text, by path: <c>[0]</c> for the first element of a root array,
/// <c>[0].items[1].amount</c> below it, <c>customer.name</c> under a root object. Property names match ignoring case,
/// as record binding does. Built only from JSON that parses.
/// </summary>
internal sealed class JsonLineMap
{
    private readonly Dictionary<string, int> _lines = new(StringComparer.OrdinalIgnoreCase);

    private JsonLineMap()
    {
    }

    public static JsonLineMap Build(string json)
    {
        var map = new JsonLineMap();
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        // One frame per open container: its path, and the next element index or the pending property name.
        var frames = new Stack<Frame>();
        var line = 1;
        long counted = 0;
        while (reader.Read())
        {
            var start = reader.TokenStartIndex;
            for (; counted < start; counted++)
            {
                if (bytes[counted] == (byte)'\n')
                {
                    line++;
                }
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    frames.Peek().Property = reader.GetString();
                    continue;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    frames.Pop();
                    continue;
            }

            var path = frames.Count == 0 ? string.Empty : frames.Peek().NextPath();
            map._lines.TryAdd(path, line);
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                frames.Push(new Frame(path, reader.TokenType == JsonTokenType.StartArray));
            }
        }

        return map;
    }

    /// <summary>
    /// The line of the value at <paramref name="path"/>, or of the nearest enclosing value that exists (a missing
    /// field is reported at its parent object), else 1.
    /// </summary>
    public int LineOf(string path)
    {
        var current = path;
        while (true)
        {
            if (_lines.TryGetValue(current, out var line))
            {
                return line;
            }

            if (current.Length == 0)
            {
                return 1;
            }

            current = Parent(current);
        }
    }

    /// <summary>The path of a value inside the record at <paramref name="recordPath"/>: <c>[2].items[0]</c>, or the bare path under a root object.</summary>
    public static string Join(string recordPath, string path) =>
        recordPath.Length == 0 ? path : path.Length == 0 ? recordPath : path[0] == '[' ? recordPath + path : $"{recordPath}.{path}";

    private static string Parent(string path)
    {
        if (path.EndsWith(']'))
        {
            return path[..path.LastIndexOf('[')];
        }

        var dot = path.LastIndexOf('.');
        var bracket = path.LastIndexOf(']');
        return dot > bracket ? path[..dot] : bracket >= 0 ? path[..(bracket + 1)] : string.Empty;
    }

    private sealed class Frame(string path, bool isArray)
    {
        private int _index;

        public string? Property { get; set; }

        public string NextPath()
        {
            if (isArray)
            {
                return $"{path}[{(_index++).ToString(CultureInfo.InvariantCulture)}]";
            }

            var name = Property ?? string.Empty;
            Property = null;
            return path.Length == 0 ? name : $"{path}.{name}";
        }
    }
}
