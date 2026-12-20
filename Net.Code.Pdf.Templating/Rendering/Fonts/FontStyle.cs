namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// A face of the document's fonts: the style within a family, and whether the family is the code font
/// (<c>theme.codeFontName</c>) instead of the body font (<c>theme.fontName</c>).
/// </summary>
/// <summary>
/// A face: bold and italic of the body family, of the code family (<paramref name="Code"/>) or of the family a style
/// names (<paramref name="Family"/>, a declared family or a standard font; null for the body family).
/// </summary>
internal readonly record struct FontStyle(bool Bold, bool Italic, bool Code = false, string? Family = null)
{
    public static FontStyle Regular { get; } = new(false, false);
}
