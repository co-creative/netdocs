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

    private static readonly FontStyle Bold = new(Bold: true, Italic: false);
    private static readonly FontStyle Italic = new(Bold: false, Italic: true);

    private static IFontMetrics Helvetica(FontStyle style) =>
        new StandardFontMetrics(FontRegistry.GetStandardFont(StandardFontFamily.Helvetica, style));

    private static StyledText Span(string text, FontStyle style = default, string? link = null) => new(text, style, link);

    [Fact]
    public void Spans_OneSegmentPerRunOfTheSameFace_MeasuredInItsOwnFace()
    {
        var lines = TextLayouter.Layout(
            [Span("Pay "), Span("before", Italic), Span(" the "), Span("due date", Bold)],
            Helvetica,
            10,
            500,
            TextAlignment.Left);

        var segments = Assert.Single(lines).Segments;
        Assert.Equal(["Pay ", "before", " the ", "due date"], segments.Select(segment => segment.Text));
        Assert.Equal([FontStyle.Regular, Italic, FontStyle.Regular, Bold], segments.Select(segment => segment.Style!.Value));
        Assert.Equal(Helvetica(Bold).MeasureWidth("due date", 10), segments[3].Width, 9);
        Assert.Equal(segments[2].Offset + segments[2].Width, segments[3].Offset, 9);
        Assert.Equal("Pay before the due date", string.Concat(segments.Select(segment => segment.Text)));
    }

    [Fact]
    public void WordAcrossSpans_StaysWhole()
    {
        // "foobar" is one word in two faces: the line breaks before it, not inside it.
        var width = Helvetica(FontStyle.Regular).MeasureWidth("aaaa foo", 10);

        var lines = TextLayouter.Layout([Span("aaaa "), Span("foo", Bold), Span("bar")], Helvetica, 10, width, TextAlignment.Left);

        Assert.Equal(2, lines.Count);
        Assert.Equal(["foo", "bar"], lines[1].Segments.Select(segment => segment.Text));
    }

    [Fact]
    public void Justify_SpreadsSpaceBetweenWordsOnly()
    {
        var spans = new[] { Span("aa "), Span("foo", Bold), Span("bar cc dd ee ff gg hh ii jj") };
        var width = Helvetica(FontStyle.Regular).MeasureWidth("aa foobar cc dd ee", 10) + 5;

        var lines = TextLayouter.Layout(spans, Helvetica, 10, width, TextAlignment.Justify);

        var first = lines[0].Segments;
        var foo = first.Single(segment => segment.Text == "foo");
        var bar = first.Single(segment => segment.Text.StartsWith("bar", StringComparison.Ordinal));
        Assert.Equal(foo.Offset + foo.Width, bar.Offset, 9);
        var last = first[^1];
        Assert.Equal(width, last.Offset + last.Width, 6);
    }

    [Fact]
    public void Justify_LineBeforeAHardBreak_IsNotStretched()
    {
        var lines = TextLayouter.Layout([Span("short line"), Span("\n", Bold), Span("next")], Helvetica, 10, 500, TextAlignment.Justify);

        Assert.Equal(2, lines.Count);
        Assert.Equal(["short line"], lines[0].Segments.Select(segment => segment.Text));
        Assert.Equal(0, lines[0].Segments[0].Offset);
    }

    [Fact]
    public void Link_IsCarriedToItsSegments_AndSplitsWithTheLine()
    {
        var width = Helvetica(FontStyle.Regular).MeasureWidth("see the full", 10);

        var lines = TextLayouter.Layout([Span("see "), Span("the full terms", link: "https://x.test")], Helvetica, 10, width, TextAlignment.Left);

        Assert.Equal(2, lines.Count);
        Assert.Equal([null, "https://x.test"], lines[0].Segments.Select(segment => segment.Link));
        Assert.Equal("https://x.test", Assert.Single(lines[1].Segments).Link);
    }

    [Fact]
    public void SoftHyphenAcrossSpans_HyphenTakesTheFaceBeforeIt()
    {
        var width = Helvetica(FontStyle.Regular).MeasureWidth("xx ", 10) + Helvetica(Bold).MeasureWidth("abc-", 10) + 0.5;

        var lines = TextLayouter.Layout([Span("xx "), Span("abc\u00AD", Bold), Span("de")], Helvetica, 10, width, TextAlignment.Left);

        Assert.Equal(2, lines.Count);
        Assert.Equal(("abc-", Bold), (lines[0].Segments[^1].Text, lines[0].Segments[^1].Style!.Value));
        Assert.Equal("de", Assert.Single(lines[1].Segments).Text);
    }
}
