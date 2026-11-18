using Net.Code.Pdf.Templating.Models;
using UglyToad.PdfPig.Fonts.Standard14Fonts;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

internal enum StandardFontFamily
{
    Helvetica,
    Times,
    Courier
}

/// <summary>
/// A font family name resolved against the template: either a declared TrueType family or a PDF standard font.
/// </summary>
internal sealed record ResolvedFontFamily(string Name, DocumentFontFamilySpec? Declared, StandardFontFamily Standard)
{
    public bool IsStandard => Declared is null;
}

/// <summary>
/// Resolves font family names: declared families first, then the PDF standard fonts and their aliases. Fonts are
/// never looked up on the operating system.
/// </summary>
internal static class FontRegistry
{
    /// <summary>The family used when <c>theme.fontName</c> is not set.</summary>
    public const string DefaultFontName = "Helvetica";

    private static readonly (string Name, StandardFontFamily Family)[] StandardNames =
    [
        ("Helvetica", StandardFontFamily.Helvetica),
        ("Arial", StandardFontFamily.Helvetica),
        ("Times", StandardFontFamily.Times),
        ("Times New Roman", StandardFontFamily.Times),
        ("Courier", StandardFontFamily.Courier),
        ("Courier New", StandardFontFamily.Courier)
    ];

    public static string StandardFontNameList { get; } = string.Join(", ", StandardNames.Select(entry => entry.Name));

    public static bool TryResolve(
        string? fontName,
        IReadOnlyList<DocumentFontFamilySpec> declaredFonts,
        out ResolvedFontFamily family)
    {
        ArgumentNullException.ThrowIfNull(declaredFonts);

        var name = string.IsNullOrWhiteSpace(fontName) ? DefaultFontName : fontName.Trim();

        foreach (var declared in declaredFonts)
        {
            if (declared.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                family = new ResolvedFontFamily(declared.Name, declared, StandardFontFamily.Helvetica);
                return true;
            }
        }

        foreach (var (standardName, standardFamily) in StandardNames)
        {
            if (standardName.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                family = new ResolvedFontFamily(standardFamily.ToString(), null, standardFamily);
                return true;
            }
        }

        family = null!;
        return false;
    }

    public static ResolvedFontFamily Resolve(string? fontName, IReadOnlyList<DocumentFontFamilySpec> declaredFonts)
    {
        if (TryResolve(fontName, declaredFonts, out var family))
        {
            return family;
        }

        throw new InvalidOperationException(UnknownFontMessage(fontName ?? string.Empty));
    }

    public static string UnknownFontMessage(string fontName)
    {
        return $"theme.fontName '{fontName}' is neither a font family declared in the fonts section nor a standard " +
            $"font ({StandardFontNameList}).";
    }

    /// <summary>The TrueType file for <paramref name="style"/>; missing styles fall back to the regular file.</summary>
    public static string GetFontPath(DocumentFontFamilySpec family, FontStyle style)
    {
        ArgumentNullException.ThrowIfNull(family);

        var path = (style.Bold, style.Italic) switch
        {
            (true, true) => family.BoldItalic,
            (true, false) => family.Bold,
            (false, true) => family.Italic,
            _ => family.Regular
        };

        if (!string.IsNullOrWhiteSpace(path))
        {
            return path;
        }

        return !string.IsNullOrWhiteSpace(family.Regular)
            ? family.Regular
            : throw new InvalidOperationException($"fonts.{family.Name}.regular is required.");
    }

    public static Standard14Font GetStandardFont(StandardFontFamily family, FontStyle style)
    {
        return (family, style.Bold, style.Italic) switch
        {
            (StandardFontFamily.Times, false, false) => Standard14Font.TimesRoman,
            (StandardFontFamily.Times, true, false) => Standard14Font.TimesBold,
            (StandardFontFamily.Times, false, true) => Standard14Font.TimesItalic,
            (StandardFontFamily.Times, true, true) => Standard14Font.TimesBoldItalic,
            (StandardFontFamily.Courier, false, false) => Standard14Font.Courier,
            (StandardFontFamily.Courier, true, false) => Standard14Font.CourierBold,
            (StandardFontFamily.Courier, false, true) => Standard14Font.CourierOblique,
            (StandardFontFamily.Courier, true, true) => Standard14Font.CourierBoldOblique,
            (_, false, false) => Standard14Font.Helvetica,
            (_, true, false) => Standard14Font.HelveticaBold,
            (_, false, true) => Standard14Font.HelveticaOblique,
            _ => Standard14Font.HelveticaBoldOblique
        };
    }

    /// <summary>The number of leading bytes <see cref="CheckTrueTypeSignature"/> needs.</summary>
    public const int SignatureLength = 4;

    /// <summary>
    /// Checks the sfnt version of a font file: TrueType outlines (0x00010000 or 'true') are accepted; returns an
    /// error message otherwise.
    /// </summary>
    public static string? CheckTrueTypeSignature(ReadOnlySpan<byte> header, string label)
    {
        if (header.StartsWith((ReadOnlySpan<byte>)[0x00, 0x01, 0x00, 0x00]) || header.StartsWith("true"u8))
        {
            return null;
        }

        if (header.StartsWith("OTTO"u8))
        {
            return $"{label} is an OpenType font with CFF outlines; only TrueType outlines (.ttf) are supported.";
        }

        if (header.StartsWith("ttcf"u8))
        {
            return $"{label} is a TrueType collection; declare a single TrueType font file (.ttf).";
        }

        return $"{label} is not a TrueType font file (.ttf).";
    }

    /// <summary>
    /// Whether a standard (non-embedded) font can write <paramref name="character"/>. PdfPig 0.1.16 writes standard
    /// fonts with StandardEncoding, which only matches Unicode for printable ASCII, so that is the supported range.
    /// </summary>
    public static bool IsStandardFontCharacter(char character)
    {
        return character is >= ' ' and <= '~';
    }
}
