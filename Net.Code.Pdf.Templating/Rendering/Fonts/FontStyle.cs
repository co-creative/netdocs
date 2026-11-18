namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>The style of a font face within a family.</summary>
internal readonly record struct FontStyle(bool Bold, bool Italic)
{
    public static FontStyle Regular { get; } = new(false, false);
}
