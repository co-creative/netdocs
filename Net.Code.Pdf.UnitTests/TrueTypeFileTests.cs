using System.Buffers.Binary;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using UglyToad.PdfPig.Fonts.TrueType;
using UglyToad.PdfPig.Fonts.TrueType.Parser;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The TrueType reader: metrics identical to PdfPig's parser on real fonts, synthetic and hostile fonts.</summary>
public sealed class TrueTypeFileTests
{
    public static IEnumerable<string> LatoFaces() =>
    [
        "Lato-Regular.ttf", "Lato-Bold.ttf", "Lato-Italic.ttf", "Lato-BoldItalic.ttf"
    ];

    internal static byte[] Lato(string face = "Lato-Regular.ttf")
    {
        return File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", face));
    }

    [Test]
    [MethodDataSource(nameof(LatoFaces))]
    public async Task Metrics_MatchPdfPigsParserForEveryBmpCodePoint(string face)
    {
        var bytes = Lato(face);
        var reference = TrueTypeFontParser.Parse(new TrueTypeDataBytes(bytes));
        var metrics = new TrueTypeFontMetrics(bytes, face);
        var unitsPerEm = reference.GetUnitsPerEm();
        var hhea = reference.TableRegister.HorizontalHeaderTable;

        await Assert.That(metrics.Ascent).IsEqualTo(hhea.Ascent / (double)unitsPerEm);
        await Assert.That(metrics.Descent).IsEqualTo(hhea.Descent / (double)unitsPerEm);
        await Assert.That(metrics.LineGap).IsEqualTo(hhea.LineGap / (double)unitsPerEm);

        var rendered = 0;
        for (var code = 0; code <= 0xFFFF; code++)
        {
            var character = (char)code;
            var expected = reference.WindowsUnicodeCMap!.CharacterCodeToGlyphIndex(code) != 0;
            await Assert.That(expected == metrics.CanRender(character)).IsTrue().Because($"CanRender differs for U+{code:X4}.");
            if (!expected)
            {
                continue;
            }

            rendered++;
            await Assert.That(reference.TryGetAdvanceWidth(code, out var width)).IsTrue();
            await Assert.That(metrics.GetAdvanceWidth(character)).IsEqualTo(width / unitsPerEm);
        }

        await Assert.That(rendered > 1000).IsTrue().Because($"Only {rendered} characters.");
    }

    [Test]
    public async Task Lato_TablesAreRead()
    {
        var font = TrueTypeFile.Parse(Lato("Lato-BoldItalic.ttf"));

        await Assert.That(font.PostScriptName).IsEqualTo("Lato-BoldItalic");
        await Assert.That(font.UnitsPerEm).IsEqualTo(2000);
        await Assert.That(font.ItalicAngle < 0).IsTrue();
        await Assert.That(font.IsFixedPitch).IsFalse();
        await Assert.That(font.WeightClass).IsEqualTo(700);
        Assert.NotNull(font.CapHeight);
        await Assert.That(font.GetGlyphId(0x1D400)).IsEqualTo(0);
        await Assert.That(font.GetGlyphId('é')).IsNotEqualTo(0);
        await Assert.That(font.GetGlyph(font.GetGlyphId('A')).Length > 0).IsTrue();
        await Assert.That(font.GetGlyph(font.GetGlyphId(' ')).Length).IsEqualTo(0);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Synthetic_NonBmpCompositeAndLocaFormats(bool longLoca)
    {
        var builder = new SyntheticTrueTypeFont { LongLoca = longLoca };
        var a = builder.Map('A');
        var bold = builder.Map(0x1D400);
        var component = builder.AddUnmapped();
        var composite = builder.MapComposite(0x00C5, a, component);
        var font = TrueTypeFile.Parse(builder.Build());

        await Assert.That(font.IndexToLocFormat).IsEqualTo(longLoca ? 1 : 0);
        await Assert.That(font.NumGlyphs).IsEqualTo(builder.GlyphCount);
        await Assert.That(font.PostScriptName).IsEqualTo("Synthetic-Regular");
        await Assert.That(font.GetGlyphId('A')).IsEqualTo(a);
        await Assert.That(font.GetGlyphId(0x1D400)).IsEqualTo(bold);
        await Assert.That(font.GetGlyphId(0x00C5)).IsEqualTo(composite);
        await Assert.That(font.GetGlyphId('B')).IsEqualTo(0);
        await Assert.That(font.GetGlyphId(0x10FFFF)).IsEqualTo(0);
        await Assert.That(font.GetGlyphId(-1)).IsEqualTo(0);
        await Assert.That(font.GetAdvanceWidth(bold)).IsEqualTo(400 + bold);
        await Assert.That(font.GetComponents(composite)).IsEquivalentTo([a, component], CollectionOrdering.Matching);
        await Assert.That(font.GetComponents(a)).IsEmpty();
        await Assert.That(font.ItalicAngle).IsEqualTo(-12);
        await Assert.That(font.CapHeight).IsEqualTo((short)700);

        var metrics = new TrueTypeFontMetrics(builder.Build(), "Synthetic");
        await Assert.That(metrics.Ascent).IsEqualTo(0.8);
        await Assert.That(metrics.Descent).IsEqualTo(-0.2);
        await Assert.That(metrics.LineGap).IsEqualTo(0.09);
    }

    [Test]
    public async Task Format4SubtableEndingTheCmapTable_IsRead()
    {
        var builder = new SyntheticTrueTypeFont { Format4Only = true };
        var a = builder.Map('A');
        var euro = builder.Map('€');

        var font = TrueTypeFile.Parse(builder.Build());

        await Assert.That(font.GetGlyphId('A')).IsEqualTo(a);
        await Assert.That(font.GetGlyphId('€')).IsEqualTo(euro);
        await Assert.That(font.GetGlyphId('B')).IsEqualTo(0);
    }

    [Test]
    public async Task SymbolFontWithOnlyASymbolCmap_MapsItsPrivateUseCodesAndTheirLowByte()
    {
        var builder = new SyntheticTrueTypeFont { SymbolOnly = true };
        var a = builder.Map(0xF041);
        var bullet = builder.Map(0xF0B7);

        var font = TrueTypeFile.Parse(builder.Build());

        await Assert.That(font.GetGlyphId(0xF041)).IsEqualTo(a);
        await Assert.That(font.GetGlyphId('A')).IsEqualTo(a);
        await Assert.That(font.GetGlyphId(0xF0B7)).IsEqualTo(bullet);
        await Assert.That(font.GetGlyphId(0xB7)).IsEqualTo(bullet);
        await Assert.That(font.GetGlyphId('B')).IsEqualTo(0);
        await Assert.That(font.GetGlyphId(0x141)).IsEqualTo(0);
        await Assert.That(font.GetGlyphId(0x1F041)).IsEqualTo(0);

        var bytes = PdfType0FontTests.WriteDocument(font, ["A\u00B7A\uF041"]);
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(bytes);
        await Assert.That(pdf.GetPage(1).Text).IsEqualTo("A\u00B7AA");
    }

    public static IEnumerable<string> Damages() =>
    [
        "truncated", "not-truetype", "table-outside-file", "head-magic", "units-per-em", "no-glyphs",
        "hmetrics-zero", "hmetrics-too-many", "loca-beyond-glyf", "loca-decreasing", "cmap-missing-unicode",
        "cmap12-huge-group-count", "cmap12-unsorted", "cmap4-odd-segments", "table-count-huge", "missing-glyf"
    ];

    [Test]
    [MethodDataSource(nameof(Damages))]
    public async Task DamagedFont_IsRejectedWithInvalidData(string damage)
    {
        var font = Damage(damage);

        Assert.ThrowsExactly<InvalidDataException>(() => TrueTypeFile.Parse(font));
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => new TrueTypeFontMetrics(font, "Broken"));
        await Assert.That(error.Message).StartsWith("Font Broken is not a readable TrueType font: ", StringComparison.Ordinal);
    }

    [Test]
    public void CompositeReferringToAMissingGlyph_IsRejected()
    {
        var builder = new SyntheticTrueTypeFont();
        var a = builder.Map('A');
        var composite = builder.MapComposite('B', a);
        var bytes = builder.Build();

        // The component's glyph index sits 12 bytes into the composite glyph (header 10, flags 2).
        var font = TrueTypeFile.Parse(bytes);
        var glyf = SyntheticTrueTypeFont.TableOffset(bytes, "glyf");
        var glyphStart = glyf + (font.GetGlyph(0).Length + 3 & ~3) + (font.GetGlyph(a).Length + 3 & ~3);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(glyphStart + 12), 999);

        Assert.ThrowsExactly<InvalidDataException>(() => TrueTypeFile.Parse(bytes).GetComponents(composite));
    }

    [Test]
    public void RandomlyCorruptedFonts_FailOnlyWithInvalidData()
    {
        var builder = new SyntheticTrueTypeFont { LongLoca = true };
        var a = builder.Map('A');
        builder.Map(0x1D400);
        builder.MapComposite('B', a, builder.AddUnmapped());
        var original = builder.Build();
        var random = new Random(1234);

        for (var iteration = 0; iteration < 2000; iteration++)
        {
            var bytes = (byte[])original.Clone();
            for (var flips = random.Next(1, 8); flips > 0; flips--)
            {
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            }

            try
            {
                var font = TrueTypeFile.Parse(bytes);
                foreach (var code in new[] { 'A', 'B', 0x1D400, 0x41, 0xFFFF, 0x10FFFF })
                {
                    font.GetAdvanceWidth(font.GetGlyphId(code));
                }

                for (var glyph = 0; glyph < font.NumGlyphs; glyph++)
                {
                    font.GetComponents(glyph);
                }

                TrueTypeSubsetter.Subset(font, Enumerable.Range(0, font.NumGlyphs).Select(glyph => (ushort)glyph));
            }
            catch (InvalidDataException)
            {
            }
        }
    }

    private static byte[] Damage(string damage)
    {
        var builder = new SyntheticTrueTypeFont();
        builder.Map('A');
        builder.Map(0x1D400);
        var font = builder.Build();
        var head = SyntheticTrueTypeFont.TableOffset(font, "head");
        var hhea = SyntheticTrueTypeFont.TableOffset(font, "hhea");
        var loca = SyntheticTrueTypeFont.TableOffset(font, "loca");
        var cmap = SyntheticTrueTypeFont.TableOffset(font, "cmap");
        var format4 = cmap + 20;
        var format12 = cmap + (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(cmap + 16));

        switch (damage)
        {
            case "truncated":
                return font[..40];
            case "not-truetype":
                "OTTO"u8.CopyTo(font);
                break;
            case "table-outside-file":
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(SyntheticTrueTypeFont.TableRecord(font, "hmtx") + 8), 0xFFFFFFF0);
                break;
            case "head-magic":
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(head + 12), 0);
                break;
            case "units-per-em":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(head + 18), 0);
                break;
            case "no-glyphs":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(SyntheticTrueTypeFont.TableOffset(font, "maxp") + 4), 0);
                break;
            case "hmetrics-zero":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(hhea + 34), 0);
                break;
            case "hmetrics-too-many":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(hhea + 34), 60000);
                break;
            case "loca-beyond-glyf":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(loca + 6), 0xFFFF);
                break;
            case "loca-decreasing":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(loca + 2), 0x7000);
                break;
            case "cmap-missing-unicode":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(cmap + 4), 7);
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(cmap + 12), 7);
                break;
            case "cmap12-huge-group-count":
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(format12 + 12), 0x7FFFFFFF);
                break;
            case "cmap12-unsorted":
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(format12 + 16 + 12), 0x20);
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(format12 + 16 + 16), 0x20);
                break;
            case "cmap4-odd-segments":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(cmap + 12 + 2), 7);
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(format4 + 6), 3);
                break;
            case "table-count-huge":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), 0xFFFF);
                break;
            case "missing-glyf":
                "glyX"u8.CopyTo(font.AsSpan(SyntheticTrueTypeFont.TableRecord(font, "glyf")));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(damage), damage, null);
        }

        return font;
    }
}
