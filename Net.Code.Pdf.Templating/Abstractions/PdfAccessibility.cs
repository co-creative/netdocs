using System.Diagnostics.CodeAnalysis;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>The accessibility standard a rendered PDF follows.</summary>
public enum PdfAccessibility
{
    /// <summary>No accessibility standard (the default); the PDF is tagged only when tagging is on.</summary>
    None,

    /// <summary>
    /// PDF/UA-1 (ISO 14289-1): a tagged PDF with every font declared and embedded, a document title, headings that
    /// don't skip levels, and the PDF/UA identification in the XMP metadata. Combines with PDF/A-2b and PDF/A-3b.
    /// </summary>
    PdfUA1
}

/// <summary>
/// The names of <see cref="PdfAccessibility"/> levels in templates (<c>accessibility: pdfua-1</c>) and on the command
/// line (<c>--accessibility pdfua-1</c>): <c>none</c> and <c>pdfua-1</c>, case-insensitive.
/// </summary>
internal static class PdfAccessibilityNames
{
    /// <summary>The accepted names, for error messages.</summary>
    public const string AcceptedNames = "none, pdfua-1";

    /// <summary>A readable name for messages: <c>no accessibility standard</c> or <c>PDF/UA-1</c>.</summary>
    public static string ToDisplayName(PdfAccessibility accessibility)
    {
        return accessibility switch
        {
            PdfAccessibility.None => "no accessibility standard",
            PdfAccessibility.PdfUA1 => "PDF/UA-1",
            _ => throw new ArgumentOutOfRangeException(nameof(accessibility), accessibility, "Unknown accessibility standard.")
        };
    }

    /// <summary>Parses <c>none</c> or <c>pdfua-1</c> (case-insensitive, surrounding spaces ignored).</summary>
    public static bool TryParse([NotNullWhen(true)] string? name, out PdfAccessibility accessibility)
    {
        switch (name?.Trim().ToLowerInvariant())
        {
            case "none":
                accessibility = PdfAccessibility.None;
                return true;
            case "pdfua-1":
                accessibility = PdfAccessibility.PdfUA1;
                return true;
            default:
                accessibility = PdfAccessibility.None;
                return false;
        }
    }

    /// <inheritdoc cref="TryParse"/>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not an accepted name.</exception>
    public static PdfAccessibility Parse(string name)
    {
        return TryParse(name, out var accessibility)
            ? accessibility
            : throw new ArgumentException(
                $"Unknown accessibility standard '{name}'; use one of {AcceptedNames}.",
                nameof(name));
    }
}
