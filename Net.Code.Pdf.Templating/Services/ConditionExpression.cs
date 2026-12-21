using System.Globalization;
using System.Text.Json;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>How a condition looks at its field: tests its truth, or compares it with a literal.</summary>
internal enum ConditionOperator
{
    Test,
    Equal,
    NotEqual,
}

/// <summary>
/// A condition of <c>:::if</c> and of a check's <c>when:</c>: <c>path</c>, <c>not path</c>, <c>!path</c>,
/// <c>path == literal</c> or <c>path != literal</c>, where the literal is a quoted string (<c>'paid'</c> or
/// <c>"paid"</c>), a number, <c>true</c>, <c>false</c> or <c>null</c>.
/// </summary>
internal sealed record ConditionExpression(string Path, bool Negate, ConditionOperator Operator, string? LiteralJson)
{
    public const string Forms = "'field', 'not field', 'field == value' or 'field != value' (a value is 'text', a number, true, false or null)";

    /// <summary>Parses <paramref name="text"/>; on failure <paramref name="error"/> says why.</summary>
    public static bool TryParse(string text, out ConditionExpression? condition, out string? error)
    {
        condition = null;
        error = null;
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            error = "Condition is empty.";
            return false;
        }

        var (index, op) = FindOperator(trimmed);
        if (index >= 0)
        {
            var path = trimmed[..index].Trim();
            var literal = trimmed[(index + 2)..].Trim();
            if (!IsPath(path))
            {
                error = $"Condition '{trimmed}' compares '{path}', which isn't a field path; write {Forms}.";
                return false;
            }

            if (ParseLiteral(literal) is not { } json)
            {
                error = $"Condition '{trimmed}' compares with '{literal}', which isn't a value: write 'text' in quotes, a number, true, false or null.";
                return false;
            }

            condition = new ConditionExpression(path, false, op, json);
            return true;
        }

        var negate = false;
        if (trimmed.StartsWith("not ", StringComparison.OrdinalIgnoreCase))
        {
            negate = true;
            trimmed = trimmed[4..].Trim();
        }
        else if (trimmed.StartsWith('!'))
        {
            negate = true;
            trimmed = trimmed[1..].Trim();
        }

        if (trimmed.Length == 0)
        {
            error = "Condition path is empty.";
            return false;
        }

        if (!IsPath(trimmed))
        {
            error = $"Condition '{text.Trim()}' isn't a condition; write {Forms}.";
            return false;
        }

        condition = new ConditionExpression(trimmed, negate, ConditionOperator.Test, null);
        return true;
    }

    /// <summary>
    /// The condition's result for <paramref name="value"/>, the field's value (null when the record doesn't have it).
    /// As a test: true, a non-zero number, a non-empty string (<c>"true"</c> and <c>"false"</c> are booleans), an array
    /// with items and an object are true; false, 0, <c>""</c>, an empty array, null and a missing field are false.
    /// </summary>
    public bool Evaluate(JsonElement? value)
    {
        switch (Operator)
        {
            case ConditionOperator.Test:
                return IsTrue(value) != Negate;
            default:
                {
                    using var literal = JsonDocument.Parse(LiteralJson!);
                    var equal = AreEqual(value, literal.RootElement);
                    return Operator == ConditionOperator.Equal ? equal : !equal;
                }
        }
    }

    /// <summary>The truth of a value, as a condition without a comparison tests it.</summary>
    public static bool IsTrue(JsonElement? value) => value?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.String => value.Value.GetString() is { } text &&
            (bool.TryParse(text, out var parsed) ? parsed : text.Length != 0),
        JsonValueKind.Number => !value.Value.TryGetDecimal(out var number) || number != 0,
        JsonValueKind.Array => value.Value.GetArrayLength() > 0,
        JsonValueKind.Object => true,
        _ => false,
    };

    public override string ToString() => Operator switch
    {
        ConditionOperator.Test => Negate ? $"not {Path}" : Path,
        ConditionOperator.Equal => $"{Path} == {LiteralJson}",
        _ => $"{Path} != {LiteralJson}",
    };

    private static bool AreEqual(JsonElement? value, JsonElement literal)
    {
        var kind = value?.ValueKind ?? JsonValueKind.Null;
        if (kind == JsonValueKind.Undefined)
        {
            kind = JsonValueKind.Null;
        }

        return literal.ValueKind switch
        {
            JsonValueKind.Null => kind == JsonValueKind.Null,
            JsonValueKind.True or JsonValueKind.False => kind == literal.ValueKind,
            JsonValueKind.String => kind == JsonValueKind.String &&
                string.Equals(value!.Value.GetString(), literal.GetString(), StringComparison.Ordinal),
            JsonValueKind.Number => kind == JsonValueKind.Number &&
                value!.Value.TryGetDecimal(out var number) && literal.TryGetDecimal(out var expected) && number == expected,
            _ => false,
        };
    }

    // The first '==' or '!=' outside quotes (a path has no quotes, so a quote starts the literal).
    private static (int Index, ConditionOperator Operator) FindOperator(string text)
    {
        for (var i = 0; i + 1 < text.Length; i++)
        {
            if (text[i] is '\'' or '"')
            {
                return (-1, ConditionOperator.Test);
            }

            if (text[i + 1] == '=' && text[i] is '=' or '!')
            {
                return (i, text[i] == '=' ? ConditionOperator.Equal : ConditionOperator.NotEqual);
            }
        }

        return (-1, ConditionOperator.Test);
    }

    private static string? ParseLiteral(string literal)
    {
        if (literal.Length >= 2 && literal[0] is '\'' or '"' && literal[^1] == literal[0])
        {
            return JsonSerializer.Serialize(literal[1..^1]);
        }

        if (literal is "true" or "false" or "null")
        {
            return literal;
        }

        return decimal.TryParse(literal, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : null;
    }

    // A field path as placeholders write it: names, '.', and '[n]' indexes; no spaces, quotes or operators.
    private static bool IsPath(string text) =>
        text.Length != 0 && text.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '[' or ']' or '$');
}
