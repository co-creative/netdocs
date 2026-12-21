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
    public static IEnumerable<string> LatinFonts() => [.. Enum.GetNames<StandardFont>().Where(name => name is not ("Symbol" or "ZapfDingbats"))];

    [Test]
    [MethodDataSource(nameof(LatinFonts))]
    public async Task Metrics_MatchPdfPigsAfmForEveryWinAnsiCharacter(string name)
    {
        var font = Enum.Parse<StandardFont>(name);
        var metrics = new StandardFontMetrics(font);
        var reference = PdfPigStandard14.GetAdobeFontMetrics(Enum.Parse<PdfPigStandard14Font>(name));

        await Assert.That(metrics.DisplayName).IsEqualTo(reference.FontName);
        await Assert.That(metrics.Ascent).IsEqualTo(reference.BoundingBox.Top / 1000d);
        await Assert.That(metrics.Descent).IsEqualTo(reference.BoundingBox.Bottom / 1000d);
        for (var code = 0; code < 256; code++)
        {
            var codePoint = WinAnsiEncoding.ToCodePoint((byte)code);
            if (codePoint < 0)
            {
                continue;
            }

            var glyph = PdfPigWinAnsi.Instance.GetName(code);
            await Assert.That(reference.CharacterMetrics.TryGetValue(glyph, out var expected)).IsTrue().Because(glyph);
            await Assert.That(metrics.CanRender(codePoint)).IsTrue();
            await Assert.That(metrics.GetAdvanceWidth(codePoint)).IsEqualTo(expected!.Width.X / 1000d);
        }

        // ' and ` are quotesingle and grave in WinAnsi (StandardEncoding has quoteright and quoteleft there).
        await Assert.That(metrics.GetAdvanceWidth('\'')).IsEqualTo(reference.CharacterMetrics["quotesingle"].Width.X / 1000d);
        await Assert.That(metrics.GetAdvanceWidth('`')).IsEqualTo(reference.CharacterMetrics["grave"].Width.X / 1000d);
        await Assert.That(metrics.CanRender('é')).IsTrue();
        await Assert.That(metrics.CanRender('€')).IsTrue();
        await Assert.That(metrics.CanRender('Ā')).IsFalse();
        await Assert.That(metrics.CanRender(0x1D400)).IsFalse();
    }

    [Test]
    public async Task WinAnsiWidths_HelveticaSanityValues()
    {
        var helvetica = Standard14Metrics.Get(StandardFont.Helvetica);

        async Task<int> Width(char character)
        {
            await Assert.That(WinAnsiEncoding.TryEncode(character, out var code)).IsTrue();
            await Assert.That(helvetica.TryGetWidth(code, out var width)).IsTrue();
            return width;
        }

        await Assert.That(await Width(' ')).IsEqualTo(278);
        await Assert.That(await Width('é')).IsEqualTo(556);
        await Assert.That(await Width('€')).IsEqualTo(556);
        await Assert.That(await Width('–')).IsEqualTo(556);
        await Assert.That(await Width('—')).IsEqualTo(1000);
        await Assert.That(await Width('\'')).IsEqualTo(191);
        await Assert.That(await Width('’')).IsEqualTo(222);
        await Assert.That(await Width(' ')).IsEqualTo(278);
        await Assert.That(helvetica.FontBBox).IsEquivalentTo(new[] { -166, -225, 1000, 931 }, CollectionOrdering.Matching);
        await Assert.That(helvetica.CapHeight).IsEqualTo(718);
        await Assert.That(helvetica.Descender).IsEqualTo(-207);
        await Assert.That(Standard14Metrics.Get(StandardFont.HelveticaOblique).ItalicAngle).IsEqualTo(-12);
        await Assert.That(Standard14Metrics.Get(StandardFont.Courier).IsFixedPitch).IsTrue();
        await Assert.That(Standard14Metrics.Get(StandardFont.Symbol).Encoding).IsEqualTo(Standard14Encoding.BuiltIn);
    }

    [Test]
    [MethodDataSource(nameof(LatinFonts))]
    public async Task WinAnsiCodes_AllHaveGlyphsInEveryLatinFont(string name)
    {
        var data = Standard14Metrics.Get(Enum.Parse<StandardFont>(name));

        for (var code = 0; code < 256; code++)
        {
            var defined = WinAnsiEncoding.ToCodePoint((byte)code) >= 0;
            await Assert.That(defined == data.TryGetWidth((byte)code, out _)).IsTrue().Because($"Code 0x{code:X2} in {name}.");
        }
    }

    [Test]
    public async Task WinAnsi_MatchesCodePage1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var cp1252 = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        byte[] undefined = [0x81, 0x8D, 0x8F, 0x90, 0x9D];

        for (var code = 0x20; code < 256; code++)
        {
            if (code == 0x7F || undefined.Contains((byte)code))
            {
                await Assert.That(WinAnsiEncoding.ToCodePoint((byte)code)).IsEqualTo(-1);
                continue;
            }

            var expected = cp1252.GetString([(byte)code])[0];
            await Assert.That(WinAnsiEncoding.ToCodePoint((byte)code)).IsEqualTo(expected);
            await Assert.That(WinAnsiEncoding.TryEncode(expected, out var back)).IsTrue();
            await Assert.That(back).IsEqualTo(code);
        }

        await Assert.That(WinAnsiEncoding.CanEncode('\n')).IsFalse();
        await Assert.That(WinAnsiEncoding.CanEncode('Ā')).IsFalse();
        await Assert.That(WinAnsiEncoding.Encode("Café – €")).IsEquivalentTo(new byte[] { 0x43, 0x61, 0x66, 0xE9, 0x20, 0x96, 0x20, 0x80 }, CollectionOrdering.Matching);
        Assert.ThrowsExactly<InvalidOperationException>(() => WinAnsiEncoding.Encode("Ā"));
    }

    [Test]
    public async Task HelveticaWinAnsiText_ExtractsExactly()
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

        await Assert.That(Encoding.Latin1.GetString(bytes)).Contains("/BaseFont /Helvetica/Encoding /WinAnsiEncoding", StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(bytes);
        await Assert.That(pdf.GetPage(1).Text).IsEqualTo(text);
    }

    [Test]
    public async Task StandardFont_CharacterOutsideWinAnsi_IsRejected()
    {
        var font = new PdfStandardFont(StandardFont.TimesRoman, new PdfWriter(new MemoryStream()).Allocate());

        var error = Assert.ThrowsExactly<InvalidOperationException>(() => font.Encode("Ā"));
        await Assert.That(error.Message).IsEqualTo("The standard font Times-Roman cannot write 'Ā' (U+0100).");
        Assert.ThrowsExactly<NotSupportedException>(() => new PdfStandardFont(StandardFont.Symbol, font.Reference).Encode("a"));
    }
}
