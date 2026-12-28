using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// Layout resources with round numbers: a font whose characters are half its size wide and whose lines are its size high,
/// and images of 40 by 30 points.
/// </summary>
internal sealed class FixedResources : ILayoutResources
{
    public IFontMetrics GetFont(FontStyle style) => new Fixed();

    public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 40, 30, 3);

    private sealed class Fixed : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
