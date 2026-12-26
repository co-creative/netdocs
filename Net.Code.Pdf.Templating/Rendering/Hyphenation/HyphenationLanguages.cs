using System.Collections.Concurrent;
using System.Globalization;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Rendering.Hyphenation;

/// <summary>
/// The <c>hyphenate</c> settings of the theme and the styles: <c>true</c> (the language of the culture), <c>false</c>
/// or a language, and the patterns each language uses.
/// </summary>
internal static class HyphenationLanguages
{
    public const string On = "true";
    public const string Off = "false";

    /// <summary>The values an editor offers and messages list; <c>nl-BE</c> and other regions work too.</summary>
    public static IReadOnlyList<string> Names { get; } = ["nl", "fr", "de", "en-US", "en-GB"];

    // Each language is read once, the first time a document uses it.
    private static readonly ConcurrentDictionary<string, Lazy<Hyphenator>> Loaded = new(StringComparer.Ordinal);

    /// <summary>The patterns of a language tag (<c>nl</c>, <c>nl-BE</c>), or null when there are none.</summary>
    public static string? PatternsOf(string language)
    {
        ArgumentNullException.ThrowIfNull(language);

        var parts = language.Split('-');
        if (parts.Any(part => part.Length == 0 || !part.All(char.IsAsciiLetterOrDigit)))
        {
            return null;
        }

        return parts[0].ToLowerInvariant() switch
        {
            "nl" => "nl",
            "fr" => "fr",
            "de" => "de-1996",
            "en" => parts.Length == 1 || parts[^1].Equals("US", StringComparison.OrdinalIgnoreCase) ? "en-us" : "en-gb",
            _ => null,
        };
    }

    /// <summary>
    /// The language a style's text is hyphenated in, or null for none: the style's own value, else the theme's (not
    /// for headings); <c>true</c> is the language the theme names, else the culture's.
    /// </summary>
    public static string? LanguageOf(string? style, bool heading, string? theme, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        var value = style ?? (heading ? null : theme);
        if (value == On)
        {
            value = theme is null or On or Off ? culture.Name : theme;
        }

        return value is null or Off ? null : value;
    }

    /// <summary>The hyphenator for a style's text, or null when it isn't hyphenated; see <see cref="LanguageOf"/>.</summary>
    public static Hyphenator? For(string? style, bool heading, string? theme, CultureInfo culture) =>
        LanguageOf(style, heading, theme, culture) is { } language && PatternsOf(language) is { } patterns
            ? Loaded.GetOrAdd(patterns, static name => new Lazy<Hyphenator>(() => Hyphenator.Load(name))).Value
            : null;

    /// <summary>
    /// The settings that are <c>true</c> while <paramref name="culture"/> has no patterns (or is the invariant one),
    /// each as an error that starts with its key.
    /// </summary>
    public static IEnumerable<string> Validate(string? theme, IReadOnlyDictionary<string, DocumentStyleSpec>? styles, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        var settings = DocumentStyles.Elements
            .Select(entry => (Key: $"styles.{entry.Element}.hyphenate", Value: styles?.GetValueOrDefault(entry.Element)?.Hyphenate))
            .Prepend((Key: "theme.hyphenate", Value: theme));
        return settings.Select(setting => Validate(setting.Key, setting.Value, theme, culture)).OfType<string>();
    }

    /// <summary>The same check for one setting: the error, or <see langword="null"/>.</summary>
    public static string? Validate(string key, string? value, string? theme, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (value != On || LanguageOf(value, heading: false, theme, culture) is not { } language || PatternsOf(language) is not null)
        {
            return null;
        }

        var reason = culture.Name.Length == 0 ? "no culture is set" : $"there are no hyphenation patterns for '{culture.Name}'";
        return $"{key}: true hyphenates in the language of 'culture', but {reason}; set a culture of, or write, one of {string.Join(", ", Names)}.";
    }
}
