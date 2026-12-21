using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace Net.Code.Pdf.Templating.Services;

internal enum PlaceholderFilterKind
{
    Number,
    Currency,
    Percent,
    Date,
    Default
}

/// <summary>
/// The filter after <c>|</c> in a placeholder (<c>{{ path | name:argument }}</c>), parsed and checked when the
/// template is parsed. One filter per placeholder.
/// </summary>
internal sealed record PlaceholderFilter(PlaceholderFilterKind Kind, string Name, string? Argument, int? Decimals)
{
    public const string SupportedFilters = "number, currency, percent, date, default";

    private const int MaxDecimals = 15;

    /// <summary>Parses the text after <c>|</c>; throws <see cref="FormatException"/> with a template-level message.</summary>
    public static PlaceholderFilter Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var trimmed = text.Trim();
        var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
        var name = (colon < 0 ? trimmed : trimmed[..colon]).Trim();
        var argument = colon < 0 ? null : Unquote(trimmed[(colon + 1)..].Trim());

        if (name.Length == 0)
        {
            throw new FormatException($"A filter name is missing after '|'. Supported filters: {SupportedFilters}.");
        }

        switch (name.ToLowerInvariant())
        {
            case "number":
                return new PlaceholderFilter(PlaceholderFilterKind.Number, "number", argument, ParseDecimals("number", argument));

            case "percent":
                return new PlaceholderFilter(PlaceholderFilterKind.Percent, "percent", argument, ParseDecimals("percent", argument));

            case "currency":
                if (argument is not { Length: 3 } || !argument.All(char.IsAsciiLetter))
                {
                    throw new FormatException(
                        $"Filter 'currency' needs an ISO 4217 currency code such as currency:EUR, not '{argument}'.");
                }

                return new PlaceholderFilter(PlaceholderFilterKind.Currency, "currency", argument.ToUpperInvariant(), null);

            case "date":
                {
                    var format = string.IsNullOrWhiteSpace(argument) ? null : argument;

                    // 'U' converts to UTC through the machine's time zone, so the output would differ per machine.
                    if (format == "U")
                    {
                        throw new FormatException(
                            "Filter 'date' format 'U' converts to universal time with the machine's time zone. Use a " +
                            "custom format, with 'zzz' and a value that has an offset to show the offset.");
                    }

                    if (format is not null)
                    {
                        try
                        {
                            _ = new DateTime(2000, 1, 1).ToString(format, CultureInfo.InvariantCulture);
                        }
                        catch (FormatException)
                        {
                            throw new FormatException($"Filter 'date' has an invalid .NET date format '{format}'.");
                        }
                    }

                    return new PlaceholderFilter(PlaceholderFilterKind.Date, "date", format, null);
                }

            case "default":
                if (argument is null)
                {
                    throw new FormatException("Filter 'default' needs a text, such as default:\"-\".");
                }

                return new PlaceholderFilter(PlaceholderFilterKind.Default, "default", argument, null);

            default:
                throw new FormatException(
                    $"Unknown filter '{name}'. Supported filters: {SupportedFilters}." +
                    NameSuggestion.DidYouMean(name, SupportedFilters.Split(", ")));
        }
    }

    private static int? ParseDecimals(string filter, string? argument)
    {
        if (string.IsNullOrWhiteSpace(argument))
        {
            return null;
        }

        if (!int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var decimals) ||
            decimals > MaxDecimals)
        {
            throw new FormatException(
                $"Filter '{filter}' takes a number of decimals from 0 to {MaxDecimals}, not '{argument}'.");
        }

        return decimals;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
        {
            return value[1..^1];
        }

        return value;
    }
}

/// <summary>
/// Applies <see cref="PlaceholderFilter"/>s to JSON values with .NET formatting in a given culture. Numbers are read
/// as <see cref="decimal"/>, so amounts are never rounded through binary floating point.
/// </summary>
internal static class ValueFormatter
{
    private const char NoBreakSpace = ' ';
    private const char NarrowNoBreakSpace = ' ';

    // Keyed on the culture's name only, so the cached value never holds anything from the culture's NumberFormat:
    // a caller may pass a customised clone with the same name (another symbol or decimals), and that must not leak
    // into later renders. Null parts mean "take it from the culture being rendered".
    private static readonly ConcurrentDictionary<(string Code, string Culture), CurrencyFormat> CurrencyFormats = new();

    /// <summary>
    /// Formats a non-null <paramref name="value"/>; throws <see cref="FormatException"/> naming the filter and the
    /// field when the value has the wrong type. <paramref name="asciiSpaces"/> turns no-break spaces into plain
    /// spaces, for the standard fonts, which have always written plain spaces.
    /// </summary>
    public static string Format(
        PlaceholderFilter filter,
        JsonElement value,
        string field,
        CultureInfo culture,
        bool asciiSpaces)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(culture);

        var text = filter.Kind switch
        {
            PlaceholderFilterKind.Number => FormatNumber(filter, value, field, culture),
            PlaceholderFilterKind.Currency => FormatCurrency(filter, value, field, culture),
            PlaceholderFilterKind.Percent => GetNumber(filter, value, field)
                .ToString("P" + (filter.Decimals ?? 0).ToString(CultureInfo.InvariantCulture), culture),
            PlaceholderFilterKind.Date => FormatDate(filter, value, field, culture),
            _ => throw new InvalidOperationException($"Filter '{filter.Name}' doesn't format values.")
        };

        // Many fonts have no narrow no-break space (fr-BE digit grouping); a no-break space looks the same.
        text = text.Replace(NarrowNoBreakSpace, NoBreakSpace);
        return asciiSpaces ? text.Replace(NoBreakSpace, ' ') : text;
    }

    private static string FormatNumber(PlaceholderFilter filter, JsonElement value, string field, CultureInfo culture)
    {
        var number = GetNumber(filter, value, field);

        // Without an argument the value keeps its own decimals: 3 stays "3", 19.50 stays "19.50".
        var decimals = filter.Decimals ?? number.Scale;
        return number.ToString("N" + decimals.ToString(CultureInfo.InvariantCulture), culture);
    }

    private static string FormatCurrency(PlaceholderFilter filter, JsonElement value, string field, CultureInfo culture)
    {
        var number = GetNumber(filter, value, field);
        var currency = CurrencyFormats.GetOrAdd((filter.Argument!, culture.Name), key => ResolveCurrency(key.Code, culture));

        var format = (NumberFormatInfo)culture.NumberFormat.Clone();
        format.CurrencySymbol = currency.Symbol ?? format.CurrencySymbol;
        format.CurrencyDecimalDigits = currency.Decimals ?? format.CurrencyDecimalDigits;
        return number.ToString("C", format);
    }

    private static string FormatDate(PlaceholderFilter filter, JsonElement value, string field, CultureInfo culture)
    {
        var raw = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var format = filter.Argument ?? "d";

        if (raw is not null)
        {
            if (DateTime.TryParseExact(
                raw,
                [.. DataRecordValidator.DateFormats, .. DataRecordValidator.LocalDateTimeFormats],
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var local))
            {
                // Without an offset in the value, 'z' and 'K' would print the machine's own offset (or nothing).
                if (HasOffsetSpecifier(format))
                {
                    throw new FormatException(
                        $"Filter 'date' format '{format}' prints a time-zone offset, but field '{field}' is " +
                        $"{Describe(value)} without an offset. Write the value with an offset or 'Z', such as " +
                        "\"2026-02-10T14:30:00+01:00\", or remove 'z'/'K' from the format.");
                }

                return local.ToString(format, culture);
            }

            // With an offset or 'Z', the time is printed as written (never converted to the machine's time zone).
            if (DateTimeOffset.TryParseExact(
                raw,
                DataRecordValidator.OffsetDateTimeFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var withOffset))
            {
                return withOffset.ToString(format, culture);
            }
        }

        throw new FormatException(
            $"Filter 'date' needs an ISO-8601 date such as \"2026-02-10\", but field '{field}' is {Describe(value)}.");
    }

    /// <summary>
    /// Whether a custom date format contains an offset specifier ('z', 'zz', 'zzz' or 'K') outside quoted literals
    /// and escapes. A one-character format is a standard format: 'U' is rejected when the template is parsed, and
    /// the others don't print or apply an offset for a value without one.
    /// </summary>
    private static bool HasOffsetSpecifier(string format)
    {
        if (format.Length == 1)
        {
            return false;
        }

        for (var index = 0; index < format.Length; index++)
        {
            switch (format[index])
            {
                case '\\':
                    index++;
                    break;
                case '\'' or '"':
                    var closing = format.IndexOf(format[index], index + 1);
                    index = closing < 0 ? format.Length : closing;
                    break;
                case 'z' or 'K':
                    return true;
            }
        }

        return false;
    }

    private static decimal GetNumber(PlaceholderFilter filter, JsonElement value, string field)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number when value.TryGetDecimal(out var number):
                return number;
            case JsonValueKind.String when decimal.TryParse(
                value.GetString(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsed):
                return parsed;
            default:
                throw new FormatException(
                    $"Filter '{filter.Name}' needs a number, but field '{field}' is {Describe(value)}.");
        }
    }

    private static string Describe(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => $"the text \"{value.GetString()}\"",
            JsonValueKind.Number => $"the number {value.GetRawText()}",
            JsonValueKind.True or JsonValueKind.False => $"the boolean {value.GetRawText()}",
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "an array",
            _ => value.ValueKind.ToString()
        };
    }

    /// <summary>
    /// The symbol and decimals of an ISO 4217 currency for a culture: the culture's own when it uses that currency,
    /// else those of a culture that does (the currency's own country first, then the same language), else the code.
    /// </summary>
    private static CurrencyFormat ResolveCurrency(string code, CultureInfo culture)
    {
        if (TryGetRegion(culture, out var ownRegion) &&
            ownRegion.ISOCurrencySymbol.Equals(code, StringComparison.OrdinalIgnoreCase))
        {
            // The culture's own currency: its symbol and decimals, read from the culture at format time.
            return new CurrencyFormat(null, null);
        }

        var candidates = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Where(candidate => TryGetRegion(candidate, out var region) &&
                region.ISOCurrencySymbol.Equals(code, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(candidate => TryGetRegion(candidate, out var region) &&
                code.StartsWith(region.TwoLetterISORegionName, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(candidate => candidate.TwoLetterISOLanguageName.Equals(
                culture.TwoLetterISOLanguageName,
                StringComparison.OrdinalIgnoreCase))
            .ThenBy(candidate => candidate.Name, StringComparer.Ordinal);

        var match = candidates.FirstOrDefault();
        return match is null
            ? new CurrencyFormat(code, null)
            : new CurrencyFormat(match.NumberFormat.CurrencySymbol, match.NumberFormat.CurrencyDecimalDigits);
    }

    private static bool TryGetRegion(CultureInfo culture, out RegionInfo region)
    {
        region = null!;
        if (culture.IsNeutralCulture || culture.Name.Length == 0)
        {
            return false;
        }

        try
        {
            region = new RegionInfo(culture.Name);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Currency symbol and decimals; null takes the value from the culture being rendered.</summary>
    private sealed record CurrencyFormat(string? Symbol, int? Decimals);
}
