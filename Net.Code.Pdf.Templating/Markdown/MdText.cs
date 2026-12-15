using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Net.Code.Pdf.Templating.Markdown;

/// <summary>The character classes, escapes, entities and normalisations of CommonMark.</summary>
internal static partial class MdText
{
    public const string Escapable = @"[!""#$%&'()*+,./:;<=>?@[\\\]^_`{|}~-]";
    public const string Entity = "&(?:#[xX][a-fA-F0-9]{1,6}|#[0-9]{1,7}|[a-zA-Z][a-zA-Z0-9]{1,31});";

    private static readonly Lazy<FrozenDictionary<string, string>> Entities = new(LoadEntities);

    public static bool IsSpaceOrTab(char c) => c is ' ' or '\t';

    /// <summary>Unicode whitespace: the Zs category, tab, line feed, form feed and carriage return.</summary>
    public static bool IsUnicodeWhitespace(int codePoint) =>
        codePoint is '\t' or '\n' or '\f' or '\r' ||
        (codePoint <= 0xFFFF && CharUnicodeInfo.GetUnicodeCategory((char)codePoint) == UnicodeCategory.SpaceSeparator);

    /// <summary>Unicode punctuation: the P (punctuation) and S (symbol) categories.</summary>
    public static bool IsUnicodePunctuation(int codePoint)
    {
        var category = CharUnicodeInfo.GetUnicodeCategory(codePoint);
        return category is UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation
            or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation
            or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation
            or UnicodeCategory.OtherPunctuation or UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol
            or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol;
    }

    public static bool IsBlank(string text)
    {
        foreach (var c in text)
        {
            if (c is not (' ' or '\t' or '\n' or '\r' or '\f' or '\v'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Replaces backslash escapes and entity references with the characters they stand for.</summary>
    public static string Unescape(string text)
    {
        return text.Contains('\\', StringComparison.Ordinal) || text.Contains('&', StringComparison.Ordinal)
            ? EntityOrEscape().Replace(text, match => match.Value[0] == '\\' ? match.Value[1..] : DecodeEntity(match.Value))
            : text;
    }

    /// <summary>The text an entity reference (<c>&amp;name;</c>, <c>&amp;#123;</c>, <c>&amp;#x7B;</c>) stands for, or the reference itself when unknown.</summary>
    public static string DecodeEntity(string entity)
    {
        if (entity.Length > 2 && entity[1] == '#')
        {
            var hex = entity[2] is 'x' or 'X';
            var digits = entity[(hex ? 3 : 2)..^1];
            var parsed = int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var codePoint);
            return parsed && codePoint is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF)
                ? char.ConvertFromUtf32(codePoint)
                : "�";
        }

        return Entities.Value.TryGetValue(entity[1..^1], out var value) ? value : entity;
    }

    /// <summary>A link label as references compare it: brackets removed, whitespace collapsed, case folded.</summary>
    public static string NormalizeLabel(string label)
    {
        var inner = label[1..^1].Trim(' ', '\t', '\n', '\r');
        var collapsed = WhitespaceRun().Replace(inner, " ");
        // Unicode case folding: lower then upper, with the full folding of ß (and ẞ) to SS.
        return collapsed.ToLowerInvariant().ToUpperInvariant().Replace("ß", "SS", StringComparison.Ordinal);
    }

    /// <summary>
    /// Percent-encodes a destination for use as a URI: characters outside the unreserved and reserved sets as UTF-8
    /// bytes, keeping valid <c>%XX</c> sequences (as the CommonMark reference implementations do).
    /// </summary>
    public static string EncodeUri(string uri)
    {
        const string Keep = ";/?:@&=+$,-_.!~*'()#";
        var result = new StringBuilder(uri.Length);
        for (var i = 0; i < uri.Length; i++)
        {
            var c = uri[i];
            if (char.IsAsciiLetterOrDigit(c) || Keep.Contains(c, StringComparison.Ordinal))
            {
                result.Append(c);
            }
            else if (c == '%' && i + 2 < uri.Length && char.IsAsciiHexDigit(uri[i + 1]) && char.IsAsciiHexDigit(uri[i + 2]))
            {
                result.Append(uri, i, 3);
                i += 2;
            }
            else
            {
                string text;
                if (char.IsHighSurrogate(c) && i + 1 < uri.Length && char.IsLowSurrogate(uri[i + 1]))
                {
                    text = uri.Substring(i, 2);
                    i++;
                }
                else
                {
                    text = char.IsSurrogate(c) ? "�" : c.ToString();
                }

                foreach (var b in Encoding.UTF8.GetBytes(text))
                {
                    result.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
                }
            }
        }

        return result.ToString();
    }

    /// <summary>The code point at <paramref name="index"/> (a surrogate pair read as one).</summary>
    public static int CodePointAt(string text, int index) =>
        char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])
            ? char.ConvertToUtf32(text[index], text[index + 1])
            : text[index];

    /// <summary>The code point that ends just before <paramref name="index"/>.</summary>
    public static int CodePointBefore(string text, int index) =>
        index >= 2 && char.IsLowSurrogate(text[index - 1]) && char.IsHighSurrogate(text[index - 2])
            ? char.ConvertToUtf32(text[index - 2], text[index - 1])
            : text[index - 1];

    private static FrozenDictionary<string, string> LoadEntities()
    {
        using var stream = typeof(MdText).Assembly.GetManifestResourceStream("Net.Code.Pdf.Templating.entities.json")
            ?? throw new InvalidOperationException("The HTML entity table is missing from the assembly.");
        var entities = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, MdJsonContext.Default.DictionaryStringString)
            ?? throw new InvalidOperationException("The HTML entity table is empty.");
        return entities.ToFrozenDictionary(StringComparer.Ordinal);
    }

    [GeneratedRegex(@"\\" + Escapable + "|" + Entity, RegexOptions.CultureInvariant)]
    private static partial Regex EntityOrEscape();

    [GeneratedRegex(@"[ \t\r\n]+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRun();
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class MdJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
