using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Text layout measures and breaks by Unicode code point, so characters outside the BMP stay whole.</summary>
public sealed class TextLayouterTests
{
    [Test]
    public async Task MeasureWidth_CountsASurrogatePairAsOneCharacter()
    {
        var builder = new SyntheticTrueTypeFont();
        var bold = builder.Map(0x1D400);
        var metrics = new TrueTypeFontMetrics(builder.Build(), "Synthetic");

        await Assert.That(metrics.CanRender(0x1D400)).IsTrue();
        await Assert.That(metrics.CanRender(0x1D401)).IsFalse();
        await Assert.That(Math.Round(metrics.MeasureWidth("\U0001D400", 10), 9)).IsEqualTo(Math.Round((400 + bold) / 1000d * 10, 9));
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => metrics.GetAdvanceWidth(0x1D401));
        await Assert.That(error.Message).Contains("'\U0001D401' (U+1D401)", StringComparison.Ordinal);
    }

    [Test]
    public async Task SoftHyphen_FontWithoutAHyphen_NeedsNoGlyphAndDoesNotBreak()
    {
        var builder = new SyntheticTrueTypeFont();
        foreach (var character in " abcdefgh")
        {
            builder.Map(character);
        }

        var metrics = new TrueTypeFontMetrics(builder.Build(), "Synthetic");
        var width = metrics.MeasureWidth("abcd efg", 10);

        var lines = TextLayouter.Layout("abcd ef\u00ADgh", metrics, 10, width, TextAlignment.Left);

        var texts = new List<string>();
        foreach (var line in lines)
        {
            texts.Add((await Assert.That(line.Segments).HasSingleItem()).Text);
        }

        await Assert.That(texts).IsEquivalentTo(["abcd", "efgh"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task LongWordOfNonBmpCharacters_BreaksBetweenSurrogatePairs()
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

        await Assert.That(lines.Count > 1).IsTrue();
        var pieces = new List<string>();
        foreach (var line in lines)
        {
            pieces.Add((await Assert.That(line.Segments).HasSingleItem()).Text);
        }

        foreach (var piece in pieces)
        {
            await Assert.That(char.IsLowSurrogate(piece[0])).IsFalse().Because("A line starts with a low surrogate.");
            await Assert.That(char.IsHighSurrogate(piece[^1])).IsFalse().Because("A line ends with a high surrogate.");
        }
        await Assert.That(string.Concat(pieces)).IsEqualTo(word);
    }

    private static readonly FontStyle Bold = new(Bold: true, Italic: false);
    private static readonly FontStyle Italic = new(Bold: false, Italic: true);

    private static IFontMetrics Helvetica(FontStyle style) =>
        new StandardFontMetrics(FontRegistry.GetStandardFont(StandardFontFamily.Helvetica, style));

    private static StyledText Span(string text, FontStyle style = default, string? link = null) => new(text, style, link);

    [Test]
    public async Task Spans_OneSegmentPerRunOfTheSameFace_MeasuredInItsOwnFace()
    {
        var lines = TextLayouter.Layout(
            [Span("Pay "), Span("before", Italic), Span(" the "), Span("due date", Bold)],
            Helvetica,
            10,
            500,
            TextAlignment.Left);

        var segments = (await Assert.That(lines).HasSingleItem()).Segments;
        await Assert.That(segments.Select(segment => segment.Text)).IsEquivalentTo(["Pay ", "before", " the ", "due date"], CollectionOrdering.Matching);
        await Assert.That(segments.Select(segment => segment.Style!.Value)).IsEquivalentTo([FontStyle.Regular, Italic, FontStyle.Regular, Bold], CollectionOrdering.Matching);
        await Assert.That(Math.Round(segments[3].Width, 9)).IsEqualTo(Math.Round(Helvetica(Bold).MeasureWidth("due date", 10), 9));
        await Assert.That(Math.Round(segments[3].Offset, 9)).IsEqualTo(Math.Round(segments[2].Offset + segments[2].Width, 9));
        await Assert.That(string.Concat(segments.Select(segment => segment.Text))).IsEqualTo("Pay before the due date");
    }

    [Test]
    public async Task WordAcrossSpans_StaysWhole()
    {
        // "foobar" is one word in two faces: the line breaks before it, not inside it.
        var width = Helvetica(FontStyle.Regular).MeasureWidth("aaaa foo", 10);

        var lines = TextLayouter.Layout([Span("aaaa "), Span("foo", Bold), Span("bar")], Helvetica, 10, width, TextAlignment.Left);

        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[1].Segments.Select(segment => segment.Text)).IsEquivalentTo(["foo", "bar"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Justify_SpreadsSpaceBetweenWordsOnly()
    {
        var spans = new[] { Span("aa "), Span("foo", Bold), Span("bar cc dd ee ff gg hh ii jj") };
        var width = Helvetica(FontStyle.Regular).MeasureWidth("aa foobar cc dd ee", 10) + 5;

        var lines = TextLayouter.Layout(spans, Helvetica, 10, width, TextAlignment.Justify);

        var first = lines[0].Segments;
        var foo = first.Single(segment => segment.Text == "foo");
        var bar = first.Single(segment => segment.Text.StartsWith("bar", StringComparison.Ordinal));
        await Assert.That(Math.Round(bar.Offset, 9)).IsEqualTo(Math.Round(foo.Offset + foo.Width, 9));
        var last = first[^1];
        await Assert.That(Math.Round(last.Offset + last.Width, 6)).IsEqualTo(Math.Round(width, 6));
    }

    [Test]
    public async Task Justify_LineBeforeAHardBreak_IsNotStretched()
    {
        var lines = TextLayouter.Layout([Span("short line"), Span("\n", Bold), Span("next")], Helvetica, 10, 500, TextAlignment.Justify);

        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[0].Segments.Select(segment => segment.Text)).IsEquivalentTo(["short line"], CollectionOrdering.Matching);
        await Assert.That(lines[0].Segments[0].Offset).IsEqualTo(0);
    }

    [Test]
    public async Task Link_IsCarriedToItsSegments_AndSplitsWithTheLine()
    {
        var width = Helvetica(FontStyle.Regular).MeasureWidth("see the full", 10);

        var lines = TextLayouter.Layout([Span("see "), Span("the full terms", link: "https://x.test")], Helvetica, 10, width, TextAlignment.Left);

        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[0].Segments.Select(segment => segment.Link)).IsEquivalentTo(new string?[] { null, "https://x.test" }, CollectionOrdering.Matching);
        await Assert.That((await Assert.That(lines[1].Segments).HasSingleItem()).Link).IsEqualTo("https://x.test");
    }

    [Test]
    public async Task SoftHyphenAcrossSpans_HyphenTakesTheFaceBeforeIt()
    {
        var width = Helvetica(FontStyle.Regular).MeasureWidth("xx ", 10) + Helvetica(Bold).MeasureWidth("abc-", 10) + 0.5;

        var lines = TextLayouter.Layout([Span("xx "), Span("abc\u00AD", Bold), Span("de")], Helvetica, 10, width, TextAlignment.Left);

        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That((lines[0].Segments[^1].Text, lines[0].Segments[^1].Style!.Value)).IsEqualTo(("abc-", Bold));
        await Assert.That((await Assert.That(lines[1].Segments).HasSingleItem()).Text).IsEqualTo("de");
    }
}
