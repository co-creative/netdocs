using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Text layout measures and breaks by Unicode code point, so characters outside the BMP stay whole.</summary>
public sealed class TextLayouterTests
{
    [Fact]
    public void MeasureWidth_CountsASurrogatePairAsOneCharacter()
    {
        var builder = new SyntheticTrueTypeFont();
        var bold = builder.Map(0x1D400);
        var metrics = new TrueTypeFontMetrics(builder.Build(), "Synthetic");

        Assert.True(metrics.CanRender(0x1D400));
        Assert.False(metrics.CanRender(0x1D401));
        Assert.Equal((400 + bold) / 1000d * 10, metrics.MeasureWidth("\U0001D400", 10), 9);
        var error = Assert.Throws<InvalidOperationException>(() => metrics.GetAdvanceWidth(0x1D401));
        Assert.Contains("'\U0001D401' (U+1D401)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SoftHyphen_FontWithoutAHyphen_NeedsNoGlyphAndDoesNotBreak()
    {
        var builder = new SyntheticTrueTypeFont();
        foreach (var character in " abcdefgh")
        {
            builder.Map(character);
        }

        var metrics = new TrueTypeFontMetrics(builder.Build(), "Synthetic");
        var width = metrics.MeasureWidth("abcd efg", 10);

        var lines = TextLayouter.Layout("abcd ef\u00ADgh", metrics, 10, width, TextAlignment.Left);

        Assert.Equal(["abcd", "efgh"], lines.Select(line => Assert.Single(line.Segments).Text));
    }

    [Fact]
    public void LongWordOfNonBmpCharacters_BreaksBetweenSurrogatePairs()
    {
        var builder = new SyntheticTrueTypeFont();
        builder.Map(' ');
        for (var code = 0x1D400; code < 0x1D410; code++)
        {
            builder.Map(code);
        }

        var metrics = new TrueTypeFontMetrics(builder.Build(), "Synthetic");
        var word = string.Concat(Enumerable.Range(0x1D400, 16).Select(char.ConvertFromUtf32));

        // Each glyph is about 0.4 em: at 10 pt a 13 pt line holds three of them.
        var lines = TextLayouter.Layout(word, metrics, 10, 13, TextAlignment.Left);

        Assert.True(lines.Count > 1);
        var pieces = lines.Select(line => Assert.Single(line.Segments).Text).ToList();
        Assert.All(pieces, piece =>
        {
            Assert.False(char.IsLowSurrogate(piece[0]), "A line starts with a low surrogate.");
            Assert.False(char.IsHighSurrogate(piece[^1]), "A line ends with a high surrogate.");
        });
        Assert.Equal(word, string.Concat(pieces));
    }
}
