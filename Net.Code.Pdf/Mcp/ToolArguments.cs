using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Mcp;

/// <summary>The arguments of one tool call, read with a clear message when one has the wrong type.</summary>
internal sealed class ToolArguments(IDictionary<string, JsonElement>? values)
{
    private readonly IDictionary<string, JsonElement> _values = values ?? new Dictionary<string, JsonElement>();

    /// <summary>The argument, or null when it is missing or JSON null.</summary>
    public JsonElement? Raw(string name) =>
        _values.TryGetValue(name, out var value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? value
            : null;

    /// <summary>Refuses arguments the tool doesn't take: ignoring one would answer another question than was asked.</summary>
    public void RequireKnown(IReadOnlyList<string> known)
    {
        var unknown = _values.Keys.Where(name => !known.Contains(name, StringComparer.Ordinal)).ToList();
        if (unknown.Count == 0)
        {
            return;
        }

        var problems = unknown.Select(name => NameSuggestion.Find(name, known) is { } suggestion
            ? $"Unknown argument '{name}'. Did you mean '{suggestion}'?"
            : $"Unknown argument '{name}'.");
        throw new ToolArgumentException($"{string.Join(" ", problems)} " + (known.Count == 0
            ? "The tool takes no arguments."
            : $"The tool takes: {string.Join(", ", known)}."));
    }

    public string? String(string name) => Raw(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        { } value => throw Wrong(name, "a string", value),
    };

    public string RequiredString(string name) =>
        String(name) ?? throw new ToolArgumentException($"The argument '{name}' is required.");

    public bool Bool(string name) => Raw(name) switch
    {
        null => false,
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        { } value => throw Wrong(name, "true or false", value),
    };

    public int? Int(string name) => Raw(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.Number } value when value.TryGetInt32(out var number) => number,
        { } value => throw Wrong(name, "an integer", value),
    };

    public IReadOnlyList<int>? Ints(string name) => Raw(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.Array } value => [.. value.EnumerateArray().Select(item =>
            item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number)
                ? number
                : throw Wrong(name, "an array of integers", value))],
        { } value => throw Wrong(name, "an array of integers", value),
    };

    private static ToolArgumentException Wrong(string name, string expected, JsonElement value) =>
        new(string.Create(CultureInfo.InvariantCulture, $"The argument '{name}' must be {expected}, not {value.ValueKind}."));
}

/// <summary>A tool argument that is missing, of the wrong type or contradicts another.</summary>
internal sealed class ToolArgumentException(string message) : ArgumentException(message);
