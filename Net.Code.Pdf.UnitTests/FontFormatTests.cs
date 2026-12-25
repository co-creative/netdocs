using System.Buffers.Binary;
using System.Text;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Fonts as they are distributed: WOFF, WOFF2 and OpenType with CFF outlines (issue #3).</summary>
public sealed class FontFormatTests
{
    private static string FontPath(string name) =>
        Path.Combine(Path.GetDirectoryName(TemplateRenderingIntegrationTests.ExamplePath("x"))!, "..", "Net.Code.Pdf.UnitTests", "Fonts", name);

    private static byte[] Font(string name) => File.ReadAllBytes(FontPath(name));

    private static byte[] Render(string file, string text, string? conformance = null) => Render(Font(file), text, conformance, file);

    private static byte[] Render(byte[] font, string text, string? conformance = null, string file = "font.otf")
    {
        var template = $"---\nfonts:\n  Test:\n    regular: {file}\ntheme:\n  fontName: Test\n" +
            (conformance is null ? string.Empty : $"conformance: {conformance}\n") + $"---\n{text}\n";
        var options = new TemplateOptions { Assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { [file] = font }) };
        return DocumentTemplate.Parse(template, options).Render(new { });
    }

    private static Dictionary<string, byte[]> Tables(byte[] font)
    {
        var tables = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = 12 + (i * 16);
            var tag = Encoding.Latin1.GetString(font, record, 4);
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            tables[tag] = font.AsSpan(offset, length).ToArray();
        }

        return tables;
    }

    [Test]
    public async Task Woff_DecodesToTheSameTables()
    {
        var decoded = Tables(WebFontDecoder.Decode(Font("TestWeb-Regular.woff")));
        var original = Tables(Font("TestWeb-Regular.ttf"));

        await Assert.That(decoded.Keys.Order()).IsEquivalentTo(original.Keys.Order(), CollectionOrdering.Matching);
        foreach (var (tag, table) in original)
        {
            await Assert.That(decoded[tag]).IsEquivalentTo(table, CollectionOrdering.Matching).Because(tag);
        }
    }

    [Test]
    public async Task Woff2_DecodesToTheSameGlyphsAndMetrics()
    {
        var decoded = TrueTypeFile.Parse(WebFontDecoder.Decode(Font("TestWeb-Regular.woff2")));
        var original = TrueTypeFile.Parse(Font("TestWeb-Regular.ttf"));

        await Assert.That(decoded.NumGlyphs).IsEqualTo(original.NumGlyphs);
        for (var glyph = 0; glyph < original.NumGlyphs; glyph++)
        {
            await Assert.That(decoded.GetAdvanceWidth(glyph)).IsEqualTo(original.GetAdvanceWidth(glyph));
            await Assert.That(decoded.GetComponents(glyph)).IsEquivalentTo(original.GetComponents(glyph), CollectionOrdering.Matching);
            var (a, b) = (decoded.GetGlyph(glyph).ToArray(), original.GetGlyph(glyph).ToArray());
            await Assert.That(a.Length == 0).IsEqualTo(b.Length == 0).Because($"glyph {glyph}");
            if (a.Length != 0)
            {
                // Contour count and bounding box; the points are checked by rendering below.
                await Assert.That(a[..10]).IsEquivalentTo(b[..10], CollectionOrdering.Matching).Because($"glyph {glyph}");
            }
        }

        foreach (var codePoint in "Factuur € 1.234,50 café".EnumerateRunes())
        {
            await Assert.That(decoded.GetGlyphId(codePoint.Value)).IsEqualTo(original.GetGlyphId(codePoint.Value));
        }
    }

    [Test]
    public async Task Woff2_RendersLikeTheTrueTypeFont()
    {
        const string Text = "Factuur € 1.234,50 café garçon";

        using var fromWoff2 = PdfDocument.Open(Render("TestWeb-Regular.woff2", Text));
        using var fromTtf = PdfDocument.Open(Render("TestWeb-Regular.ttf", Text));

        var woff2Letters = fromWoff2.GetPage(1).Letters.Select(letter => (letter.Value, Math.Round(letter.BoundingBox.Width, 3), Math.Round(letter.BoundingBox.Height, 3)));
        var ttfLetters = fromTtf.GetPage(1).Letters.Select(letter => (letter.Value, Math.Round(letter.BoundingBox.Width, 3), Math.Round(letter.BoundingBox.Height, 3)));
        await Assert.That(fromWoff2.GetPage(1).Text).Contains(Text, StringComparison.Ordinal);
        await Assert.That(woff2Letters).IsEquivalentTo(ttfLetters, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Woff_Renders()
    {
        using var document = PdfDocument.Open(Render("TestWeb-Regular.woff", "Café € 12"));

        await Assert.That(document.GetPage(1).Text).Contains("Café € 12", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("TestCff-Regular.otf", "+TestCff-Regular")]
    [Arguments("TestCffSubrs-Regular.otf", "+TestCffSubrs-Regular")]
    public async Task CffFont_IsEmbeddedAsASubsetUnderACidFontType0(string file, string name)
    {
        var bytes = Render(file, "Factuur € 1.234,50 café garçon");
        using var document = PdfDocument.Open(bytes);
        var pdf = Encoding.Latin1.GetString(bytes);

        await Assert.That(document.GetPage(1).Text).Contains("Factuur € 1.234,50 café garçon", StringComparison.Ordinal);
        await Assert.That(pdf).Contains("/Subtype /CIDFontType0", StringComparison.Ordinal);
        await Assert.That(pdf).Contains("/FontFile3", StringComparison.Ordinal);
        await Assert.That(pdf).Contains("/Subtype /OpenType", StringComparison.Ordinal);
        await Assert.That(pdf).DoesNotContain("/CIDToGIDMap", StringComparison.Ordinal);
        await Assert.That(document.GetPage(1).Letters[0].FontName).EndsWith(name, StringComparison.Ordinal);
        await Assert.That(bytes.Length).IsLessThan(Font(file).Length);
    }

    [Test]
    [Arguments("TestCff-Regular.otf")]
    [Arguments("TestCffSubrs-Regular.otf")]
    public async Task CffSubset_LooksLikeTheWholeFont(string file)
    {
        const string Text = "Factuur € 1.234,50 café garçon";
        var whole = Font(file);
        ForbidSubsetting(whole);
        using var subset = PdfDocument.Open(Render(file, Text));
        using var reference = PdfDocument.Open(Render(whole, Text));

        // PdfPig draws the outlines, so the bounding boxes follow every subroutine.
        await Assert.That(reference.GetPage(1).Letters[0].FontName).DoesNotContain("+");
        await Assert.That(subset.GetPage(1).Letters.Select(letter => (letter.Value, letter.BoundingBox.ToString())))
            .IsEquivalentTo(reference.GetPage(1).Letters.Select(letter => (letter.Value, letter.BoundingBox.ToString())), CollectionOrdering.Matching);
    }

    [Test]
    public async Task CffSubset_KeepsOnlyWhatTheGlyphsUse_AndCanBeSubsetAgain()
    {
        var font = TrueTypeFile.Parse(Font("TestCffSubrs-Regular.otf"));
        var a = font.GetGlyphId('a');

        var one = CffSubsetter.Subset(font, [a])!;
        var all = CffSubsetter.Subset(font, Enumerable.Range(0, font.NumGlyphs).Select(glyph => (ushort)glyph))!;
        var parsed = TrueTypeFile.Parse(one, requireCharacterMap: false);

        await Assert.That(one.Length).IsLessThan(all.Length / 2);
        await Assert.That(parsed.IsCff).IsTrue();
        await Assert.That(parsed.NumGlyphs).IsEqualTo(font.NumGlyphs);
        await Assert.That(parsed.GetAdvanceWidth(a)).IsEqualTo(font.GetAdvanceWidth(a));
        await Assert.That(CffSubsetter.Subset(parsed, [a])!.AsSpan().SequenceEqual(one)).IsTrue();
        await Assert.That(TrueTypeSubsetter.Checksum(one)).IsEqualTo(0xB1B0AFBAu);
    }

    [Test]
    public async Task DamagedCff_GivesNoSubset_AndNeverAnotherException()
    {
        var font = TrueTypeFile.Parse(Font("TestCffSubrs-Regular.otf"));
        font.TryGetTable("CFF ", out var table);
        var kept = new SortedSet<ushort>([0, font.GetGlyphId('a'), font.GetGlyphId('g')]);

        // A cut-off table never gives a subset; a changed byte gives one or none.
        for (var length = 0; length < table.Length; length += 97)
        {
            await Assert.That(CffSubsetter.SubsetTable(table.Span[..length], font.NumGlyphs, kept)).IsNull();
        }

        for (var at = 0; at < table.Length; at += 3)
        {
            var damaged = table.ToArray();
            damaged[at] ^= 0xFF;
            _ = CffSubsetter.SubsetTable(damaged, font.NumGlyphs, kept);
        }
    }

    [Test]
    public async Task CffFont_InAReviewPage_IsASubset()
    {
        var font = TrueTypeFile.Parse(Font("TestCffSubrs-Regular.otf"));

        var web = TrueTypeFile.Parse(WebFontSubsetter.Subset(font, "abc".Select(character => (int)character), "np-test"));

        await Assert.That(web.IsCff).IsTrue();
        await Assert.That(web.PostScriptName).IsEqualTo("np-test");
        await Assert.That(web.GetGlyphId('b')).IsEqualTo(font.GetGlyphId('b'));
        await Assert.That(web.GetGlyphId('d')).IsEqualTo((ushort)0);
        await Assert.That(web.Data.Length).IsLessThan(font.Data.Length / 2);
    }

    // Sets the bit "no subsetting" of OS/2 fsType.
    private static void ForbidSubsetting(byte[] font)
    {
        for (var record = 12; ; record += 16)
        {
            if (font.AsSpan(record, 4).SequenceEqual("OS/2"u8))
            {
                font[(int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8)) + 8] |= 0x01;
                return;
            }
        }
    }

    [Test]
    public async Task CffFont_WorksForPdfA()
    {
        using var document = PdfDocument.Open(Render("TestCff-Regular.otf", "Archief", "pdfa-2b"));

        await Assert.That(document.GetPage(1).Text).Contains("Archief", StringComparison.Ordinal);
    }

    [Test]
    public async Task CffFont_IsNotCidKeyed()
    {
        var font = TrueTypeFile.Parse(Font("TestCff-Regular.otf"));

        await Assert.That(font.IsCff).IsTrue();
        await Assert.That(font.IsCidKeyed).IsFalse();
    }

    [Test]
    public async Task Woff2_KnowsTheSpecificationsTags()
    {
        await Assert.That(WebFontDecoder.KnownTagCount).IsEqualTo(63);
    }

    [Test]
    public async Task DamagedWoff2_FailsValidationWithTheFont()
    {
        var woff2 = Font("TestWeb-Regular.woff2");
        var damaged = woff2[..(woff2.Length / 2)];
        var options = new TemplateOptions { Assets = new InMemoryAssetProvider(new Dictionary<string, byte[]> { ["bad.woff2"] = damaged }) };

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            DocumentTemplate.Parse("---\nfonts:\n  Test:\n    regular: bad.woff2\ntheme:\n  fontName: Test\n---\nText\n", options));

        await Assert.That(exception.Message).Contains("'bad.woff2' can't be read", StringComparison.Ordinal);
    }
}
