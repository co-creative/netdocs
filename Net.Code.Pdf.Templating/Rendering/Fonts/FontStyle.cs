namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// A face: bold and italic of the body family, of the code family (<paramref name="Code"/>) or of the family a style
/// names (<paramref name="Family"/>, a declared family or a standard font; null for the body family).
/// <paramref name="Fallback"/> above 0 sets the text in that family of <c>theme.fallbackFonts</c> (1 for the first)
/// instead; the other values stay what the text had, for the layout report.
/// </summary>
internal readonly record struct FontStyle(bool Bold, bool Italic, bool Code = false, string? Family = null, int Fallback = 0)
{
    public static FontStyle Regular { get; } = new(false, false);
}
