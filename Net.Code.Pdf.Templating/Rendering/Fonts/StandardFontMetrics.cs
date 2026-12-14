using Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>
/// Metrics of a PDF standard font from Adobe's font metrics (<see cref="Standard14Metrics"/>). The line box uses
/// the font bounding box, which gives line heights close to the matching TrueType fonts (Helvetica 1.156 em, Arial
/// 1.15 em).
/// </summary>
internal sealed class StandardFontMetrics : IFontMetrics
{
    private const double Thousand = 1000d;
    private const byte WinAnsiQuoteLeft = 0x91;
    private const byte WinAnsiQuoteRight = 0x92;

    public StandardFontMetrics(StandardFont font)
    {
        Font = font;
        Data = Standard14Metrics.Get(font);
        DisplayName = Data.PostScriptName;
        Ascent = Data.FontBBox[3] / Thousand;
        Descent = Data.FontBBox[1] / Thousand;
    }

    public StandardFont Font { get; }

    public Standard14FontData Data { get; }

    public string DisplayName { get; }

    public double Ascent { get; }

    public double Descent { get; }

    public double LineGap => 0;

    public bool CanRender(int codePoint) => TryGetCode(codePoint, out var code) && Data.TryGetWidth(code, out _);

    public double GetAdvanceWidth(int codePoint)
    {
        if (!TryGetCode(codePoint, out var code) || !Data.TryGetWidth(code, out var width))
        {
            throw new InvalidOperationException(
                $"The standard font {DisplayName} cannot write {FontMetricsExtensions.DescribeCodePoint(codePoint)}; declare a " +
                "TrueType font in the fonts section and use it as theme.fontName.");
        }

        return width / Thousand;
    }

    // PdfPigPainter writes standard fonts with StandardEncoding, which matches Unicode only for printable ASCII and
    // shows quoteright for ' and quoteleft for `: the widths are those of WinAnsi's quoteright and quoteleft codes.
    // The painter on the own writer encodes with WinAnsiEncoding.TryEncode instead.
    private bool TryGetCode(int codePoint, out byte code)
    {
        code = 0;
        if (Data.Encoding != Standard14Encoding.WinAnsi || codePoint is < ' ' or > '~')
        {
            return false;
        }

        code = codePoint switch
        {
            '\'' => WinAnsiQuoteRight,
            '`' => WinAnsiQuoteLeft,
            _ => (byte)codePoint
        };
        return true;
    }
}
