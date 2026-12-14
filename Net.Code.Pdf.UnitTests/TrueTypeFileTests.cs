using System.Buffers.Binary;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using UglyToad.PdfPig.Fonts.TrueType;
using UglyToad.PdfPig.Fonts.TrueType.Parser;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The TrueType reader: metrics identical to PdfPig's parser on real fonts, synthetic and hostile fonts.</summary>
public sealed class TrueTypeFileTests
{
    public static TheoryData<string> LatoFaces => new()
    {
        "Lato-Regular.ttf", "Lato-Bold.ttf", "Lato-Italic.ttf", "Lato-BoldItalic.ttf"
    };

    internal static byte[] Lato(string face = "Lato-Regular.ttf")
    {
        return File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fiscal-certifications", "fonts", face));
    }

    [Theory]
    [MemberData(nameof(LatoFaces))]
    public void Metrics_MatchPdfPigsParserForEveryBmpCodePoint(string face)
    {
        var bytes = Lato(face);
        var reference = TrueTypeFontParser.Parse(new TrueTypeDataBytes(bytes));
        var metrics = new TrueTypeFontMetrics(bytes, face);
        var unitsPerEm = reference.GetUnitsPerEm();
        var hhea = reference.TableRegister.HorizontalHeaderTable;

        Assert.Equal(hhea.Ascent / (double)unitsPerEm, metrics.Ascent);
        Assert.Equal(hhea.Descent / (double)unitsPerEm, metrics.Descent);
        Assert.Equal(hhea.LineGap / (double)unitsPerEm, metrics.LineGap);

        var rendered = 0;
        for (var code = 0; code <= 0xFFFF; code++)
        {
            var character = (char)code;
            var expected = reference.WindowsUnicodeCMap!.CharacterCodeToGlyphIndex(code) != 0;
            Assert.True(expected == metrics.CanRender(character), $"CanRender differs for U+{code:X4}.");
            if (!expected)
            {
                continue;
            }

            rendered++;
            Assert.True(reference.TryGetAdvanceWidth(code, out var width));
            Assert.Equal(width / unitsPerEm, metrics.GetAdvanceWidth(character));
        }

        Assert.True(rendered > 1000, $"Only {rendered} characters.");
    }

    [Fact]
    public void Lato_TablesAreRead()
    {
        var font = TrueTypeFile.Parse(Lato("Lato-BoldItalic.ttf"));

        Assert.Equal("Lato-BoldItalic", font.PostScriptName);
        Assert.Equal(2000, font.UnitsPerEm);
        Assert.True(font.ItalicAngle < 0);
        Assert.False(font.IsFixedPitch);
        Assert.Equal(700, font.WeightClass);
        Assert.NotNull(font.CapHeight);
        Assert.Equal(0, font.GetGlyphId(0x1D400));
        Assert.NotEqual(0, font.GetGlyphId('é'));
        Assert.True(font.GetGlyph(font.GetGlyphId('A')).Length > 0);
        Assert.Equal(0, font.GetGlyph(font.GetGlyphId(' ')).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Synthetic_NonBmpCompositeAndLocaFormats(bool longLoca)
    {
        var builder = new SyntheticTrueTypeFont { LongLoca = longLoca };
        var a = builder.Map('A');
        var bold = builder.Map(0x1D400);
        var component = builder.AddUnmapped();
        var composite = builder.MapComposite(0x00C5, a, component);
        var font = TrueTypeFile.Parse(builder.Build());

        Assert.Equal(longLoca ? 1 : 0, font.IndexToLocFormat);
        Assert.Equal(builder.GlyphCount, font.NumGlyphs);
        Assert.Equal("Synthetic-Regular", font.PostScriptName);
        Assert.Equal(a, font.GetGlyphId('A'));
        Assert.Equal(bold, font.GetGlyphId(0x1D400));
        Assert.Equal(composite, font.GetGlyphId(0x00C5));
        Assert.Equal(0, font.GetGlyphId('B'));
        Assert.Equal(0, font.GetGlyphId(0x10FFFF));
        Assert.Equal(0, font.GetGlyphId(-1));
        Assert.Equal(400 + bold, font.GetAdvanceWidth(bold));
        Assert.Equal([a, component], font.GetComponents(composite));
        Assert.Empty(font.GetComponents(a));
        Assert.Equal(-12, font.ItalicAngle);
        Assert.Equal((short)700, font.CapHeight);

        var metrics = new TrueTypeFontMetrics(builder.Build(), "Synthetic");
        Assert.Equal(0.8, metrics.Ascent);
        Assert.Equal(-0.2, metrics.Descent);
        Assert.Equal(0.09, metrics.LineGap);
    }

    [Fact]
    public void Format4SubtableEndingTheCmapTable_IsRead()
    {
        var builder = new SyntheticTrueTypeFont { Format4Only = true };
        var a = builder.Map('A');
        var euro = builder.Map('€');

        var font = TrueTypeFile.Parse(builder.Build());

        Assert.Equal(a, font.GetGlyphId('A'));
        Assert.Equal(euro, font.GetGlyphId('€'));
        Assert.Equal(0, font.GetGlyphId('B'));
    }

    [Fact]
    public void SymbolFontWithOnlyASymbolCmap_MapsItsPrivateUseCodesAndTheirLowByte()
    {
        var builder = new SyntheticTrueTypeFont { SymbolOnly = true };
        var a = builder.Map(0xF041);
        var bullet = builder.Map(0xF0B7);

        var font = TrueTypeFile.Parse(builder.Build());

        Assert.Equal(a, font.GetGlyphId(0xF041));
        Assert.Equal(a, font.GetGlyphId('A'));
        Assert.Equal(bullet, font.GetGlyphId(0xF0B7));
        Assert.Equal(bullet, font.GetGlyphId(0xB7));
        Assert.Equal(0, font.GetGlyphId('B'));
        Assert.Equal(0, font.GetGlyphId(0x141));
        Assert.Equal(0, font.GetGlyphId(0x1F041));

        var bytes = PdfType0FontTests.WriteDocument(font, ["A\u00B7A\uF041"]);
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("A\u00B7AA", pdf.GetPage(1).Text);
    }

    public static TheoryData<string> Damages => new()
    {
        "truncated", "not-truetype", "table-outside-file", "head-magic", "units-per-em", "no-glyphs",
        "hmetrics-zero", "hmetrics-too-many", "loca-beyond-glyf", "loca-decreasing", "cmap-missing-unicode",
        "cmap12-huge-group-count", "cmap12-unsorted", "cmap4-odd-segments", "table-count-huge", "missing-glyf"
    };

    [Theory]
    [MemberData(nameof(Damages))]
    public void DamagedFont_IsRejectedWithInvalidData(string damage)
    {
        var font = Damage(damage);

        Assert.Throws<InvalidDataException>(() => TrueTypeFile.Parse(font));
        var error = Assert.Throws<InvalidOperationException>(() => new TrueTypeFontMetrics(font, "Broken"));
        Assert.StartsWith("Font Broken is not a readable TrueType font: ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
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

        Assert.Throws<InvalidDataException>(() => TrueTypeFile.Parse(bytes).GetComponents(composite));
    }

    [Fact]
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
