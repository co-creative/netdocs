using System.Buffers.Binary;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Font subsets keep glyph ids and metrics, hold only the used outlines and have valid checksums.</summary>
public sealed class TrueTypeSubsetterTests
{
    [Theory]
    [MemberData(nameof(TrueTypeFileTests.LatoFaces), MemberType = typeof(TrueTypeFileTests))]
    public void LatoSubset_ParsesBackWithTheSameGlyphIdsAndTheWidthsOfTheKeptGlyphs(string face)
    {
        var original = TrueTypeFile.Parse(TrueTypeFileTests.Lato(face));
        var used = "Café – 12 €, Ångström".EnumerateRunes().Select(rune => original.GetGlyphId(rune.Value)).ToArray();

        var bytes = TrueTypeSubsetter.Subset(original, used);
        var subset = TrueTypeFile.Parse(bytes, requireCharacterMap: false);

        Assert.True(bytes.Length < original.Data.Length / 4, $"Subset {bytes.Length} of {original.Data.Length} bytes.");
        Assert.Equal(original.NumGlyphs, subset.NumGlyphs);
        Assert.Equal(original.UnitsPerEm, subset.UnitsPerEm);
        Assert.Equal(original.Ascender, subset.Ascender);
        var kept = TrueTypeSubsetter.Closure(original, used);
        for (var glyph = 0; glyph < original.NumGlyphs; glyph++)
        {
            // Dropped glyphs have zero metrics, except the last long metric, whose width the glyphs after it share.
            var keepsWidth = kept.Contains((ushort)glyph) || glyph == original.NumberOfHMetrics - 1;
            Assert.Equal(keepsWidth ? original.GetAdvanceWidth(glyph) : 0, subset.GetAdvanceWidth(glyph));
            var expected = kept.Contains((ushort)glyph) ? original.GetGlyph(glyph).ToArray() : [];
            Assert.Equal(expected, subset.GetGlyph(glyph).ToArray());
        }

        AssertValidTableDirectory(bytes, ["glyf", "head", "hhea", "hmtx", "loca", "maxp"]);
    }

    [Fact]
    public void Subset_KeepsHintingTablesWhenPresent()
    {
        var original = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        var bytes = TrueTypeSubsetter.Subset(original, [original.GetGlyphId('A')]);
        var expected = new[] { "cvt ", "fpgm", "prep" }.Where(tag => original.TryGetTable(tag, out _));

        var tags = AssertValidTableDirectory(bytes, ["glyf", "head", "hhea", "hmtx", "loca", "maxp"]);
        Assert.All(expected, tag => Assert.Contains(tag, tags));
        Assert.DoesNotContain("cmap", tags);
        Assert.DoesNotContain("name", tags);
    }

    [Fact]
    public void Subset_KeepsCompositeComponentsRecursively()
    {
        var builder = new SyntheticTrueTypeFont { LongLoca = true };
        var a = builder.Map('A');
        var unused = builder.Map('U');
        var inner = builder.AddUnmapped();
        var middle = builder.MapComposite('M', inner);
        var outer = builder.MapComposite('O', a, middle);
        var original = TrueTypeFile.Parse(builder.Build());

        var subset = TrueTypeFile.Parse(TrueTypeSubsetter.Subset(original, [outer]), requireCharacterMap: false);

        Assert.Equal([0, a, inner, middle, outer], TrueTypeSubsetter.Closure(original, [outer]).Select(glyph => (int)glyph));
        Assert.Equal(0, subset.IndexToLocFormat);
        Assert.Empty(subset.GetGlyph(unused).ToArray());
        foreach (var glyph in new[] { 0, a, inner, middle, outer })
        {
            Assert.Equal(original.GetGlyph(glyph).ToArray(), subset.GetGlyph(glyph).ToArray());
        }
    }

    [Fact]
    public void Subset_DependsOnTheGlyphSetOnly()
    {
        var original = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        ushort[] glyphs = [original.GetGlyphId('b'), original.GetGlyphId('a'), original.GetGlyphId('b')];
        ushort[] reordered = [original.GetGlyphId('a'), original.GetGlyphId('b')];

        Assert.Equal(TrueTypeSubsetter.Subset(original, glyphs), TrueTypeSubsetter.Subset(original, reordered));
        var tag = TrueTypeSubsetter.SubsetTag(TrueTypeSubsetter.Subset(original, glyphs));
        Assert.Matches("^[A-Z]{6}$", tag);
        Assert.Equal(tag, TrueTypeSubsetter.SubsetTag(TrueTypeSubsetter.Subset(original, reordered)));
        Assert.NotEqual(tag, TrueTypeSubsetter.SubsetTag(TrueTypeSubsetter.Subset(original, [original.GetGlyphId('c')])));
    }

    [Fact]
    public void SubsetTag_DiffersBetweenFacesWithTheSameGlyphSet()
    {
        // Lato-Regular and Lato-Bold have the same glyph order: the same glyph ids are different outlines.
        var regular = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        var bold = TrueTypeFile.Parse(TrueTypeFileTests.Lato("Lato-Bold.ttf"));
        ushort[] glyphs = [regular.GetGlyphId('a'), regular.GetGlyphId('b')];
        Assert.Equal(glyphs, new[] { bold.GetGlyphId('a'), bold.GetGlyphId('b') });

        var regularTag = Assert.Single(BaseFontTags(PdfType0FontTests.WriteDocument(regular, ["ab"])));
        var boldTag = Assert.Single(BaseFontTags(PdfType0FontTests.WriteDocument(bold, ["ab"])));

        Assert.NotEqual(regularTag, boldTag);
        Assert.Equal(regularTag, Assert.Single(BaseFontTags(PdfType0FontTests.WriteDocument(regular, ["ba"]))));
    }

    private static IEnumerable<string> BaseFontTags(byte[] pdf)
    {
        return System.Text.RegularExpressions.Regex
            .Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/BaseFont /([A-Z]{6})\+")
            .Select(match => match.Groups[1].Value)
            .Distinct();
    }

    [Fact]
    public void Subset_GlyphOutsideTheFont_IsRejected()
    {
        var original = TrueTypeFile.Parse(new SyntheticTrueTypeFont().Build());

        Assert.Throws<ArgumentOutOfRangeException>(() => TrueTypeSubsetter.Subset(original, [5]));
    }

    /// <summary>Checks the directory (sorted, search fields), every table checksum and the whole-font checksum.</summary>
    private static List<string> AssertValidTableDirectory(byte[] font, string[] required)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var searchRange = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(6));
        var entrySelector = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(8));
        var rangeShift = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(10));
        Assert.Equal(16 << entrySelector, searchRange);
        Assert.True(searchRange <= count * 16 && searchRange * 2 > count * 16);
        Assert.Equal((count * 16) - searchRange, rangeShift);

        var tags = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var record = 12 + (16 * i);
            var tag = Encoding.ASCII.GetString(font, record, 4);
            var checksum = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 4));
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            Assert.Equal(0, offset % 4);
            var table = font.AsSpan(offset, length).ToArray();
            if (tag == "head")
            {
                BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(8), 0);
            }

            Assert.Equal(TrueTypeSubsetter.Checksum(table), checksum);
            tags.Add(tag);
        }

        Assert.Equal(tags.Order(StringComparer.Ordinal), tags);
        Assert.All(required, tag => Assert.Contains(tag, tags));
        Assert.Equal(0xB1B0AFBA, TrueTypeSubsetter.Checksum(font));
        return tags;
    }
}
