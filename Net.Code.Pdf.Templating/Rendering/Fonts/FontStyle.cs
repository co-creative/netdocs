namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// A face of the document's fonts: the style within a family, and whether the family is the code font
/// (<c>theme.codeFontName</c>) instead of the body font (<c>theme.fontName</c>).
/// </summary>
internal readonly record struct FontStyle(bool Bold, bool Italic, bool Code = false, bool Heading = false)
{
    public static FontStyle Regular { get; } = new(false, false);
}
