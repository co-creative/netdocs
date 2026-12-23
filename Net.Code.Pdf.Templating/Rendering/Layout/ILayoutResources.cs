using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>What the layout engine needs to know about fonts and images, without reading or writing a PDF.</summary>
internal interface ILayoutResources
{
    /// <summary>Metrics of the document font (<c>theme.fontName</c>) in the given style.</summary>
    IFontMetrics GetFont(FontStyle style);

    /// <summary>
    /// The face to set <paramref name="codePoint"/> in when <paramref name="style"/>'s face has no glyph for it: the
    /// first fallback family (<c>theme.fallbackFonts</c>) that has one, or null.
    /// </summary>
    FontStyle? Fallback(FontStyle style, int codePoint) => null;

    /// <summary>Whether the document has fallback fonts; without them text is never split by face.</summary>
    bool HasFallbacks => false;

    /// <summary>Format and pixel size of the image an image block refers to.</summary>
    ImageInfo GetImage(string imagePath);
}
