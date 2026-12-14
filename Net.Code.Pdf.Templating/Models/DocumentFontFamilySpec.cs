namespace Net.Code.Pdf.Templating.Models;

/// <summary>
/// A font family declared in the template's <c>fonts:</c> front matter: TrueType files per style, relative to the
/// template. Missing styles fall back to <see cref="Regular"/>.
/// </summary>
internal sealed class DocumentFontFamilySpec
{
    public string Name { get; init; } = string.Empty;

    public string? Regular { get; init; }

    public string? Bold { get; init; }

    public string? Italic { get; init; }

    public string? BoldItalic { get; init; }
}
