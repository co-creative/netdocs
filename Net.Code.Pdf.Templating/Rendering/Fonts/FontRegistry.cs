using System.Globalization;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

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

    /// <summary>The code family used when <c>theme.codeFontName</c> is not set.</summary>
    public const string DefaultCodeFontName = "Courier";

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

    /// <summary>The code family: <c>theme.codeFontName</c>, or Courier when it isn't set.</summary>
    public static bool TryResolveCode(
        string? codeFontName,
        IReadOnlyList<DocumentFontFamilySpec> declaredFonts,
        out ResolvedFontFamily family)
    {
        return TryResolve(string.IsNullOrWhiteSpace(codeFontName) ? DefaultCodeFontName : codeFontName, declaredFonts, out family);
    }

    public static string UnknownFontMessage(string fontName, string key = "theme.fontName")
    {
        return $"{key} '{fontName}' is neither a font family declared in the fonts section nor a standard " +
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

    public static StandardFont GetStandardFont(StandardFontFamily family, FontStyle style)
    {
        return (family, style.Bold, style.Italic) switch
        {
            (StandardFontFamily.Times, false, false) => StandardFont.TimesRoman,
            (StandardFontFamily.Times, true, false) => StandardFont.TimesBold,
            (StandardFontFamily.Times, false, true) => StandardFont.TimesItalic,
            (StandardFontFamily.Times, true, true) => StandardFont.TimesBoldItalic,
            (StandardFontFamily.Courier, false, false) => StandardFont.Courier,
            (StandardFontFamily.Courier, true, false) => StandardFont.CourierBold,
            (StandardFontFamily.Courier, false, true) => StandardFont.CourierOblique,
            (StandardFontFamily.Courier, true, true) => StandardFont.CourierBoldOblique,
            (_, false, false) => StandardFont.Helvetica,
            (_, true, false) => StandardFont.HelveticaBold,
            (_, false, true) => StandardFont.HelveticaOblique,
            _ => StandardFont.HelveticaBoldOblique
        };
    }

    /// <summary>The number of leading bytes <see cref="CheckTrueTypeSignature"/> needs.</summary>
    public const int SignatureLength = 4;

    /// <summary>
    /// Checks the sfnt version of a font file (after <see cref="WebFontDecoder"/>): TrueType outlines (0x00010000 or
    /// 'true') and CFF outlines ('OTTO') are accepted; returns an error message otherwise.
    /// </summary>
    public static string? CheckTrueTypeSignature(ReadOnlySpan<byte> header, string label)
    {
        if (header.StartsWith((ReadOnlySpan<byte>)[0x00, 0x01, 0x00, 0x00]) || header.StartsWith("true"u8) || header.StartsWith("OTTO"u8))
        {
            return null;
        }

        if (header.StartsWith("ttcf"u8))
        {
            return $"{label} is a font collection; declare a single font file ({SupportedFontFiles}).";
        }

        return $"{label} is not a font file ({SupportedFontFiles}).";
    }

    /// <summary>The font files a template can declare, for messages.</summary>
    public const string SupportedFontFiles = ".ttf, .otf, .woff or .woff2";

    private static readonly string[] FontFileExtensions = [".ttf", ".otf", ".woff", ".woff2"];

    /// <summary>Whether a path names a font file a template can declare, by its extension.</summary>
    public static bool IsFontFileName(string path) =>
        FontFileExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The font file as the renderer reads it: a WOFF or WOFF2 file unpacked (<see cref="WebFontDecoder"/>), any
    /// other file as it is. Returns an error message instead when it can't: a damaged web font, a WOFF2 font in the
    /// browser, a CID-keyed CFF font.
    /// </summary>
    public static (byte[]? Font, string? Error) ReadFontFile(byte[] file, string label)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (WebFontDecoder.IsWoff2(file) && !WebFontDecoder.CanDecodeWoff2)
        {
            return (null, $"{label} is a WOFF2 font, which can't be read in the browser; convert it to .ttf, .otf or .woff.");
        }

        byte[] font;
        try
        {
            font = WebFontDecoder.Decode(file);
        }
        catch (InvalidDataException ex)
        {
            return (null, $"{label} can't be read: {ex.Message}");
        }

        if (CheckTrueTypeSignature(font, label) is { } error)
        {
            return (null, error);
        }

        if (font.AsSpan().StartsWith("OTTO"u8))
        {
            try
            {
                if (TrueTypeFile.Parse(font).IsCidKeyed)
                {
                    return (null, $"{label} is a CID-keyed OpenType font (CFF with a CID mapping), which isn't supported; use the .ttf version of the font.");
                }
            }
            catch (InvalidDataException ex)
            {
                return (null, $"{label} can't be read: {ex.Message}");
            }
        }

        return (font, null);
    }

    /// <summary>
    /// Checks the embedding permissions of a TrueType font (OS/2 fsType); returns an error message when the font
    /// can't be embedded: a restricted licence (bit 0x0002 without the less restrictive 0x0004 or 0x0008, which win
    /// in fonts that set several, as the OpenType spec says) or bitmap embedding only (0x0200; a PDF needs the
    /// outlines). No-subsetting (0x0100) is allowed: such a font is embedded whole.
    /// </summary>
    public static string? CheckEmbeddingPermission(ReadOnlySpan<byte> font, string label)
    {
        if (TrueTypeFile.ReadFsType(font) is not { } fsType)
        {
            return null;
        }

        const ushort lessRestrictive = TrueTypeFile.PreviewAndPrintEmbedding | TrueTypeFile.EditableEmbedding;
        var value = string.Create(CultureInfo.InvariantCulture, $"0x{fsType:X4}");
        if ((fsType & TrueTypeFile.RestrictedLicenseEmbedding) != 0 && (fsType & lessRestrictive) == 0)
        {
            return $"{label} doesn't permit embedding (OS/2 fsType {value}, restricted licence); use a font whose licence allows embedding.";
        }

        if ((fsType & TrueTypeFile.BitmapEmbeddingOnly) != 0)
        {
            return $"{label} permits embedding only bitmaps (OS/2 fsType {value}); a PDF needs the outlines, so use another font.";
        }

        return null;
    }

    /// <summary>
    /// Whether a standard (non-embedded) font can write <paramref name="codePoint"/>: the Latin standard fonts are
    /// written with WinAnsiEncoding (<see cref="Standard14.WinAnsiEncoding"/>), and Adobe's metrics have a width
    /// for every character it holds.
    /// </summary>
    public static bool IsStandardFontCharacter(int codePoint)
    {
        return Standard14.WinAnsiEncoding.CanEncode(codePoint);
    }
}
