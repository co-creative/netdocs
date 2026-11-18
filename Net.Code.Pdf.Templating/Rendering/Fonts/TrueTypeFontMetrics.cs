using UglyToad.PdfPig.Fonts.TrueType;
using UglyToad.PdfPig.Fonts.TrueType.Parser;

namespace Net.Code.Pdf.Templating.Rendering.Fonts;

/// <summary>Metrics of an embedded TrueType font, read from its hhea, head, cmap and hmtx tables.</summary>
internal sealed class TrueTypeFontMetrics : IFontMetrics
{
    private readonly TrueTypeFont _font;
    private readonly double _unitsPerEm;

    public TrueTypeFontMetrics(byte[] fontBytes, string displayName)
    {
        ArgumentNullException.ThrowIfNull(fontBytes);

        FontBytes = fontBytes;
        DisplayName = displayName;

        try
        {
            _font = TrueTypeFontParser.Parse(new TrueTypeDataBytes(fontBytes));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidOperationException($"Font {displayName} is not a readable TrueType font: {ex.Message}", ex);
        }

        var horizontalHeader = _font.TableRegister.HorizontalHeaderTable
            ?? throw new InvalidOperationException($"Font {displayName} has no hhea table.");

        if (_font.WindowsUnicodeCMap is null)
        {
            throw new InvalidOperationException($"Font {displayName} has no Windows Unicode cmap.");
        }

        _unitsPerEm = _font.GetUnitsPerEm();
        Ascent = horizontalHeader.Ascent / _unitsPerEm;
        Descent = horizontalHeader.Descent / _unitsPerEm;
        LineGap = horizontalHeader.LineGap / _unitsPerEm;
    }

    public byte[] FontBytes { get; }

    public string DisplayName { get; }

    public double Ascent { get; }

    public double Descent { get; }

    public double LineGap { get; }

    public bool CanRender(char character)
    {
        return _font.WindowsUnicodeCMap!.CharacterCodeToGlyphIndex(character) != 0;
    }

    public double GetAdvanceWidth(char character)
    {
        if (!CanRender(character) || !_font.TryGetAdvanceWidth(character, out var width))
        {
            throw new InvalidOperationException(
                $"Font {DisplayName} has no glyph for '{character}' (U+{(int)character:X4}).");
        }

        return width / _unitsPerEm;
    }
}
