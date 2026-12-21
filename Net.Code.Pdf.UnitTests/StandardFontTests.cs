using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.Standard14;
using Net.Code.Pdf.Templating.Rendering.Pdf;
using UglyToad.PdfPig;
using PdfPigStandard14 = UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14;
using PdfPigStandard14Font = UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font;
using PdfPigWinAnsi = UglyToad.PdfPig.Fonts.Encodings.WinAnsiEncoding;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Standard fonts on the own Core14 tables: Adobe's widths by WinAnsi code, WinAnsi encoding and writing.</summary>
public sealed class StandardFontTests
{
    public static TheoryData<string> LatinFonts => new(Enum.GetNames<StandardFont>().Where(name => name is not ("Symbol" or "ZapfDingbats")));

    [Theory]
    [MemberData(nameof(LatinFonts))]
    public void Metrics_MatchPdfPigsAfmForEveryWinAnsiCharacter(string name)
    {
        var font = Enum.Parse<StandardFont>(name);
        var metrics = new StandardFontMetrics(font);
        var reference = PdfPigStandard14.GetAdobeFontMetrics(Enum.Parse<PdfPigStandard14Font>(name));

        Assert.Equal(reference.FontName, metrics.DisplayName);
        Assert.Equal(reference.BoundingBox.Top / 1000d, metrics.Ascent);
        Assert.Equal(reference.BoundingBox.Bottom / 1000d, metrics.Descent);
        for (var code = 0; code < 256; code++)
        {
            var codePoint = WinAnsiEncoding.ToCodePoint((byte)code);
            if (codePoint < 0)
            {
                continue;
            }

            var glyph = PdfPigWinAnsi.Instance.GetName(code);
            Assert.True(reference.CharacterMetrics.TryGetValue(glyph, out var expected), glyph);
            Assert.True(metrics.CanRender(codePoint));
            Assert.Equal(expected.Width.X / 1000d, metrics.GetAdvanceWidth(codePoint));
        }

        // ' and ` are quotesingle and grave in WinAnsi (StandardEncoding has quoteright and quoteleft there).
        Assert.Equal(reference.CharacterMetrics["quotesingle"].Width.X / 1000d, metrics.GetAdvanceWidth('\''));
        Assert.Equal(reference.CharacterMetrics["grave"].Width.X / 1000d, metrics.GetAdvanceWidth('`'));
        Assert.True(metrics.CanRender('é'));
        Assert.True(metrics.CanRender('€'));
        Assert.False(metrics.CanRender('Ā'));
        Assert.False(metrics.CanRender(0x1D400));
    }

    [Fact]
    public void WinAnsiWidths_HelveticaSanityValues()
    {
        var helvetica = Standard14Metrics.Get(StandardFont.Helvetica);

        int Width(char character)
        {
            Assert.True(WinAnsiEncoding.TryEncode(character, out var code));
            Assert.True(helvetica.TryGetWidth(code, out var width));
            return width;
        }

        Assert.Equal(278, Width(' '));
        Assert.Equal(556, Width('é'));
        Assert.Equal(556, Width('€'));
        Assert.Equal(556, Width('–'));
        Assert.Equal(1000, Width('—'));
        Assert.Equal(191, Width('\''));
        Assert.Equal(222, Width('’'));
        Assert.Equal(278, Width(' '));
        Assert.Equal(new[] { -166, -225, 1000, 931 }, helvetica.FontBBox);
        Assert.Equal(718, helvetica.CapHeight);
        Assert.Equal(-207, helvetica.Descender);
        Assert.Equal(-12, Standard14Metrics.Get(StandardFont.HelveticaOblique).ItalicAngle);
        Assert.True(Standard14Metrics.Get(StandardFont.Courier).IsFixedPitch);
        Assert.Equal(Standard14Encoding.BuiltIn, Standard14Metrics.Get(StandardFont.Symbol).Encoding);
    }

    [Theory]
    [MemberData(nameof(LatinFonts))]
    public void WinAnsiCodes_AllHaveGlyphsInEveryLatinFont(string name)
    {
        var data = Standard14Metrics.Get(Enum.Parse<StandardFont>(name));

        for (var code = 0; code < 256; code++)
        {
            var defined = WinAnsiEncoding.ToCodePoint((byte)code) >= 0;
            Assert.True(defined == data.TryGetWidth((byte)code, out _), $"Code 0x{code:X2} in {name}.");
        }
    }

    [Fact]
    public void WinAnsi_MatchesCodePage1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var cp1252 = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        byte[] undefined = [0x81, 0x8D, 0x8F, 0x90, 0x9D];

        for (var code = 0x20; code < 256; code++)
        {
            if (code == 0x7F || undefined.Contains((byte)code))
            {
                Assert.Equal(-1, WinAnsiEncoding.ToCodePoint((byte)code));
                continue;
            }

            var expected = cp1252.GetString([(byte)code])[0];
            Assert.Equal(expected, WinAnsiEncoding.ToCodePoint((byte)code));
            Assert.True(WinAnsiEncoding.TryEncode(expected, out var back));
            Assert.Equal(code, back);
        }

        Assert.False(WinAnsiEncoding.CanEncode('\n'));
        Assert.False(WinAnsiEncoding.CanEncode('Ā'));
        Assert.Equal([0x43, 0x61, 0x66, 0xE9, 0x20, 0x96, 0x20, 0x80], WinAnsiEncoding.Encode("Café – €"));
        Assert.Throws<InvalidOperationException>(() => WinAnsiEncoding.Encode("Ā"));
    }

    [Fact]
    public void HelveticaWinAnsiText_ExtractsExactly()
    {
        const string text = "Café – 12 € “quoted” Œuvre Ÿ ‰ • ™ …";
        var bytes = MinimalPdf.Write((writer, resources) =>
        {
            var font = new PdfStandardFont(StandardFont.Helvetica, writer.Allocate());
            resources["Font"] = new PdfDictionary { ["F1"] = font.Reference };
            var content = new PdfContentBuilder().BeginText().SetFont("F1", 12).MoveText(72, 700)
                .ShowText(font.Encode(text)).EndText();
            font.Write(writer);
            return content;
        });

        Assert.Contains("/BaseFont /Helvetica/Encoding /WinAnsiEncoding", Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(bytes);
        Assert.Equal(text, pdf.GetPage(1).Text);
    }

    [Fact]
    public void StandardFont_CharacterOutsideWinAnsi_IsRejected()
    {
        var font = new PdfStandardFont(StandardFont.TimesRoman, new PdfWriter(new MemoryStream()).Allocate());

        var error = Assert.Throws<InvalidOperationException>(() => font.Encode("Ā"));
        Assert.Equal("The standard font Times-Roman cannot write 'Ā' (U+0100).", error.Message);
        Assert.Throws<NotSupportedException>(() => new PdfStandardFont(StandardFont.Symbol, font.Reference).Encode("a"));
    }
}
