using System.Diagnostics.CodeAnalysis;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>The PDF/A conformance level of a rendered PDF.</summary>
public enum PdfConformance
{
    /// <summary>A plain PDF (the default).</summary>
    None,

    /// <summary>
    /// PDF/A-2b (ISO 19005-2, level B): every font embedded, an sRGB output intent and XMP metadata. Doesn't allow
    /// attachments.
    /// </summary>
    PdfA2B,

    /// <summary>PDF/A-3b (ISO 19005-3, level B): as PDF/A-2b, and allows attachments (associated files).</summary>
    PdfA3B
}

/// <summary>
/// The names of <see cref="PdfConformance"/> levels in templates (<c>conformance: pdfa-3b</c>) and on the command line
/// (<c>--conformance pdfa-3b</c>): <c>none</c>, <c>pdfa-2b</c> and <c>pdfa-3b</c>, case-insensitive.
/// </summary>
internal static class PdfConformanceNames
{
    /// <summary>The accepted names, for error messages.</summary>
    public const string AcceptedNames = "none, pdfa-2b, pdfa-3b";

    /// <summary>The name of <paramref name="conformance"/>: <c>none</c>, <c>pdfa-2b</c> or <c>pdfa-3b</c>.</summary>
    public static string ToName(PdfConformance conformance)
    {
        return conformance switch
        {
            PdfConformance.None => "none",
            PdfConformance.PdfA2B => "pdfa-2b",
            PdfConformance.PdfA3B => "pdfa-3b",
            _ => throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "Unknown conformance level.")
        };
    }

    /// <summary>A readable name for messages: <c>no conformance level</c>, <c>PDF/A-2b</c> or <c>PDF/A-3b</c>.</summary>
    public static string ToDisplayName(PdfConformance conformance)
    {
        return conformance switch
        {
            PdfConformance.None => "no conformance level",
            PdfConformance.PdfA2B => "PDF/A-2b",
            PdfConformance.PdfA3B => "PDF/A-3b",
            _ => throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "Unknown conformance level.")
        };
    }

    /// <summary>Parses <c>none</c>, <c>pdfa-2b</c> or <c>pdfa-3b</c> (case-insensitive, surrounding spaces ignored).</summary>
    public static bool TryParse([NotNullWhen(true)] string? name, out PdfConformance conformance)
    {
        switch (name?.Trim().ToLowerInvariant())
        {
            case "none":
                conformance = PdfConformance.None;
                return true;
            case "pdfa-2b":
                conformance = PdfConformance.PdfA2B;
                return true;
            case "pdfa-3b":
                conformance = PdfConformance.PdfA3B;
                return true;
            default:
                conformance = PdfConformance.None;
                return false;
        }
    }

    /// <inheritdoc cref="TryParse"/>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not an accepted name.</exception>
    public static PdfConformance Parse(string name)
    {
        return TryParse(name, out var conformance)
            ? conformance
            : throw new ArgumentException(
                $"Unknown conformance level '{name}'; use one of {AcceptedNames}.",
                nameof(name));
    }
}
