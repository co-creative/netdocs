using System.Globalization;
using System.Text.Json;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Checks a record against the template's <c>data:</c> declaration before it is bound: every required field present
/// and not <c>null</c>, every value of its declared type. Fields the declaration doesn't name are allowed. Property
/// names match ignoring case, as binding does.
/// </summary>
internal static class DataRecordValidator
{
    /// <summary>The date form a <c>date</c> field takes (also read by the <c>date</c> filter).</summary>
    internal static readonly string[] DateFormats = ["yyyy-MM-dd"];

    /// <summary>The date-time forms without an offset that a <c>datetime</c> field takes (and the <c>date</c> filter reads).</summary>
    internal static readonly string[] LocalDateTimeFormats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF"];

    /// <summary>The date-time forms with an offset or <c>Z</c> that a <c>datetime</c> field takes (and the <c>date</c> filter reads).</summary>
    internal static readonly string[] OffsetDateTimeFormats = ["yyyy-MM-ddTHH:mmK", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.FFFFFFFK"];

    /// <summary>Every problem of <paramref name="record"/>, each with the JSON path of its value and the declaring field.</summary>
    public static IReadOnlyList<DataProblem> Validate(DataShape shape, JsonElement record)
    {
        var problems = new List<DataProblem>();
        CheckFields(shape.Fields, record, string.Empty, problems);
        return problems;
    }

    private static void CheckFields(IReadOnlyList<DataField> fields, JsonElement value, string prefix, List<DataProblem> problems)
    {
        foreach (var field in fields)
        {
            var path = prefix.Length == 0 ? field.Name : $"{prefix}.{field.Name}";
            if (!TryGetProperty(value, field.Name, out var property))
            {
                if (!field.Optional)
                {
                    problems.Add(new DataProblem(path, "is missing", field.Line));
                }

                continue;
            }

            if (property.ValueKind == JsonValueKind.Null)
            {
                if (!field.Optional)
                {
                    problems.Add(new DataProblem(path, "is null, but it is required", field.Line));
                }

                continue;
            }

            CheckValue(field, field.Kind, property, path, problems);
        }
    }

    private static void CheckValue(DataField field, DataFieldKind kind, JsonElement value, string path, List<DataProblem> problems)
    {
        switch (kind)
        {
            case DataFieldKind.Object:
                if (value.ValueKind != JsonValueKind.Object)
                {
                    problems.Add(new DataProblem(path, $"should be an object, but is {Describe(value)}", field.Line));
                    return;
                }

                CheckFields(field.Children, value, path, problems);
                return;
            case DataFieldKind.Array:
                {
                    if (value.ValueKind != JsonValueKind.Array)
                    {
                        problems.Add(new DataProblem(path, $"should be an array, but is {Describe(value)}", field.Line));
                        return;
                    }

                    var index = 0;
                    foreach (var item in value.EnumerateArray())
                    {
                        var itemPath = $"{path}[{index.ToString(CultureInfo.InvariantCulture)}]";
                        if (item.ValueKind == JsonValueKind.Null)
                        {
                            problems.Add(new DataProblem(itemPath, "is null", field.Line));
                        }
                        else
                        {
                            CheckValue(field, field.ItemKind ?? DataFieldKind.Any, item, itemPath, problems);
                        }

                        index++;
                    }

                    return;
                }
            default:
                if (!IsOfKind(kind, value))
                {
                    problems.Add(new DataProblem(path, $"should be {Expected(kind)}, but is {Describe(value)}", field.Line));
                }

                return;
        }
    }

    private static bool IsOfKind(DataFieldKind kind, JsonElement value) => kind switch
    {
        DataFieldKind.String => value.ValueKind == JsonValueKind.String,
        DataFieldKind.Number => value.ValueKind == JsonValueKind.Number,
        DataFieldKind.Integer => value.ValueKind == JsonValueKind.Number && IsWhole(value),
        DataFieldKind.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        DataFieldKind.Date => value.ValueKind == JsonValueKind.String && IsDate(value.GetString()!),
        DataFieldKind.DateTime => value.ValueKind == JsonValueKind.String && IsDateTime(value.GetString()!),
        _ => true
    };

    private static bool IsWhole(JsonElement value)
    {
        if (value.TryGetDecimal(out var number))
        {
            return decimal.Truncate(number) == number;
        }

        return value.TryGetDouble(out var real) && double.IsFinite(real) && Math.Floor(real) == real;
    }

    internal static bool IsDate(string text) =>
        DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    internal static bool IsDateTime(string text) =>
        DateTime.TryParseExact(text, LocalDateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
        DateTimeOffset.TryParseExact(text, OffsetDateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static string Expected(DataFieldKind kind) => kind switch
    {
        DataFieldKind.String => "a string",
        DataFieldKind.Number => "a number",
        DataFieldKind.Integer => "a whole number",
        DataFieldKind.Boolean => "true or false",
        DataFieldKind.Date => "an ISO-8601 date string such as \"2026-02-10\"",
        DataFieldKind.DateTime => "an ISO-8601 date-time string such as \"2026-02-10T14:30:00\" or \"2026-02-10T14:30:00+01:00\"",
        _ => DataField.NameOf(kind)
    };

    private static string Describe(JsonElement value)
    {
        const int MaxLength = 40;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() is { } text && text.Length > MaxLength
                ? $"the string \"{text[..MaxLength]}...\""
                : $"the string \"{value.GetString()}\"",
            JsonValueKind.Number => $"the number {value.GetRawText()}",
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "an array",
            _ => value.ValueKind.ToString().ToLowerInvariant()
        };
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}

/// <summary>A value of a record that doesn't match the declaration: its JSON path, what is wrong, and the declaring line.</summary>
internal sealed record DataProblem(string Path, string Problem, int Line)
{
    public override string ToString() => $"'{Path}' {Problem}";
}
