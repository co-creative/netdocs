using System.Text.RegularExpressions;
using System.Xml.Linq;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;

namespace Net.Code.Pdf.Templating.Validation;

/// <summary>
/// Checks, before anything is laid out, that a document can be written with the requested conformance level,
/// attachments and XMP metadata.
/// </summary>
internal static partial class ArchivingValidator
{
    /// <summary>
    /// The error of a <c>:::paragraph</c> whose own <paramref name="fontName"/> is a standard font, which PDF/A and PDF/UA
    /// don't allow; <see langword="null"/> when it is fine.
    /// </summary>
    public static string? ValidateFont(
        PdfConformance conformance,
        PdfAccessibility accessibility,
        string key,
        string? fontName,
        IReadOnlyList<DocumentFontFamilySpec> fonts) =>
        fontName is not null && Requirement(conformance, accessibility) is { } level &&
        FontRegistry.TryResolve(fontName, fonts, out var family) && family.IsStandard
            ? NotEmbedded(key, fontName, family, level)
            : null;

    private static string NotEmbedded(string key, string fontName, ResolvedFontFamily family, string level) =>
        $"{key} '{fontName.Trim()}' is the standard font {family.Name}, which is not embedded; " +
        $"{level} every font to be embedded: declare a font in the fonts section and use it as {key}.";

    // "PDF/A-3b requires", "PDF/A-3b and PDF/UA-1 require"; null when neither is asked for.
    private static string? Requirement(PdfConformance conformance, PdfAccessibility accessibility)
    {
        var levels = new List<string>();
        if (conformance != PdfConformance.None)
        {
            levels.Add(PdfConformanceNames.ToDisplayName(conformance));
        }

        if (accessibility != PdfAccessibility.None)
        {
            levels.Add(PdfAccessibilityNames.ToDisplayName(accessibility));
        }

        return levels.Count == 0 ? null : levels.Count == 1 ? $"{levels[0]} requires" : $"{string.Join(" and ", levels)} require";
    }

    /// <summary>
    /// A conformant PDF (PDF/A, and PDF/UA) embeds every font: the document's font family must be a declared TrueType
    /// font, and so must the code family when the template has code (<paramref name="usesCodeFont"/>). With both a
    /// conformance level and an accessibility standard, one error names both.
    /// </summary>
    public static IReadOnlyList<string> ValidateFonts(
        PdfConformance conformance,
        DocumentThemeSpec? theme,
        IReadOnlyList<DocumentFontFamilySpec> fonts,
        bool usesCodeFont = false,
        PdfAccessibility accessibility = PdfAccessibility.None,
        IReadOnlyDictionary<string, DocumentStyleSpec>? styles = null)
    {
        ArgumentNullException.ThrowIfNull(fonts);

        if (Requirement(conformance, accessibility) is not { } level)
        {
            return [];
        }

        var errors = new List<string>();
        if (FontRegistry.TryResolve(theme?.FontName, fonts, out var family) && family.IsStandard)
        {
            var source = string.IsNullOrWhiteSpace(theme?.FontName)
                ? $"theme.fontName is not set, so the standard font {family.Name} is used"
                : $"theme.fontName '{theme.FontName.Trim()}' is the standard font {family.Name}";
            errors.Add(
                $"{source}, which is not embedded; {level} every font to be embedded: declare a font " +
                "in the fonts section and use it as theme.fontName.");
        }

        foreach (var (element, _) in DocumentStyles.Elements)
        {
            if (styles?.GetValueOrDefault(element)?.FontName is { } name &&
                FontRegistry.TryResolve(name, fonts, out var styled) && styled.IsStandard)
            {
                errors.Add(NotEmbedded($"styles.{element}.fontName", name, styled, level));
            }
        }

        if (usesCodeFont && FontRegistry.TryResolveCode(theme?.CodeFontName, fonts, out var code) && code.IsStandard)
        {
            var source = string.IsNullOrWhiteSpace(theme?.CodeFontName)
                ? $"the template has code and theme.codeFontName is not set, so the standard font {code.Name} is used"
                : $"the template has code and theme.codeFontName '{theme.CodeFontName.Trim()}' is the standard font {code.Name}";
            errors.Add(
                $"{source}, which is not embedded; {level} every font to be embedded: declare a font " +
                "in the fonts section and use it as theme.codeFontName.");
        }

        return errors;
    }

    /// <summary>
    /// Attachments need PDF/A-3b or no conformance level; each needs a file name (unique, case-insensitive), a
    /// <c>type/subtype</c> MIME type and a known relationship.
    /// </summary>
    public static IReadOnlyList<string> ValidateAttachments(
        PdfConformance conformance,
        IReadOnlyList<PdfAttachment>? attachments)
    {
        if (attachments is null || attachments.Count == 0)
        {
            return [];
        }

        var errors = new List<string>();
        if (conformance == PdfConformance.PdfA2B)
        {
            errors.Add(
                "Attachments require PDF/A-3b or no conformance level; PDF/A-2b doesn't allow embedded files " +
                $"({attachments.Count} attachment(s) given).");
        }

        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < attachments.Count; index++)
        {
            var attachment = attachments[index];
            var label = $"attachments[{index}]";
            if (attachment is null)
            {
                errors.Add($"{label} is null.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(attachment.FileName))
            {
                errors.Add($"{label}: the file name is empty.");
            }
            else if (attachment.FileName.IndexOfAny(['/', '\\']) >= 0 || attachment.FileName.Any(char.IsControl))
            {
                errors.Add(
                    $"{label}: the file name '{attachment.FileName}' must be a plain file name, without a directory " +
                    "or control characters.");
            }
            else if (!names.TryAdd(attachment.FileName, index))
            {
                errors.Add(
                    $"{label}: the file name '{attachment.FileName}' is already used by " +
                    $"attachments[{names[attachment.FileName]}]; attachment file names must be unique.");
            }

            if (string.IsNullOrWhiteSpace(attachment.MimeType) || !MimeType().IsMatch(attachment.MimeType))
            {
                errors.Add(
                    $"{label}: the MIME type '{attachment.MimeType}' is not a 'type/subtype' MIME type without " +
                    "parameters, such as application/xml.");
            }

            if (!Enum.IsDefined(attachment.Relationship))
            {
                errors.Add($"{label}: the relationship {(int)attachment.Relationship} is not a known relationship.");
            }
        }

        return errors;
    }

    /// <summary>
    /// A conformant PDF has an sRGB output intent, so device CMYK colour isn't allowed: a JPEG with four components
    /// (CMYK or YCCK) is rejected. Returns the error, or <see langword="null"/> when the image is allowed.
    /// </summary>
    public static string? ValidateImage(PdfConformance conformance, ImageInfo image, string label)
    {
        ArgumentNullException.ThrowIfNull(image);

        // An unknown level is reported by ResolveArchiving.
        if (conformance == PdfConformance.None || !Enum.IsDefined(conformance) ||
            image.Format != ImageFormat.Jpeg || image.Components != 4)
        {
            return null;
        }

        return $"{label} is a CMYK JPEG (4 colour components), which {PdfConformanceNames.ToDisplayName(conformance)} " +
            "doesn't allow (the document's output intent is sRGB); convert the image to RGB or grayscale.";
    }

    /// <summary>Caller XMP needs a conformance level (only PDF/A has an XMP packet) and an <c>rdf:RDF</c> element.</summary>
    public static IReadOnlyList<string> ValidateXmpMetadata(PdfConformance conformance, XDocument? xmpMetadata)
    {
        if (xmpMetadata is null)
        {
            return [];
        }

        if (conformance == PdfConformance.None)
        {
            return
            [
                "XMP metadata requires a conformance level (PDF/A-2b or PDF/A-3b); without one the PDF has no XMP " +
                "packet to merge it into."
            ];
        }

        return XmpMetadataWriter.FindRdf(xmpMetadata) is null
            ? ["XMP metadata must contain an rdf:RDF element with rdf:Description elements."]
            : [];
    }

    // RFC 6838 restricted names: type "/" subtype, no parameters.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9!#$&^_.+\-]{0,126}/[A-Za-z0-9][A-Za-z0-9!#$&^_.+\-]{0,126}$", RegexOptions.CultureInvariant)]
    private static partial Regex MimeType();
}
