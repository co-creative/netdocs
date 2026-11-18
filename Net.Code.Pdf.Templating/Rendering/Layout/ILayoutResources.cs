using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>What the layout engine needs to know about fonts and images, without reading or writing a PDF.</summary>
internal interface ILayoutResources
{
    /// <summary>Metrics of the document font (<c>theme.fontName</c>) in the given style.</summary>
    IFontMetrics GetFont(FontStyle style);

    /// <summary>Format and pixel size of the image an image block refers to.</summary>
    ImageInfo GetImage(string imagePath);
}
