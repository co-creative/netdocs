using System.Buffers.Binary;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Font subsets keep glyph ids and metrics, hold only the used outlines and have valid checksums.</summary>
public sealed class TrueTypeSubsetterTests
{
    [Test]
    [MethodDataSource(typeof(TrueTypeFileTests), nameof(TrueTypeFileTests.LatoFaces))]
    public async Task LatoSubset_ParsesBackWithTheSameGlyphIdsAndTheWidthsOfTheKeptGlyphs(string face)
    {
        var original = TrueTypeFile.Parse(TrueTypeFileTests.Lato(face));
        var used = "Café – 12 €, Ångström".EnumerateRunes().Select(rune => original.GetGlyphId(rune.Value)).ToArray();

        var bytes = TrueTypeSubsetter.Subset(original, used);
        var subset = TrueTypeFile.Parse(bytes, requireCharacterMap: false);

        await Assert.That(bytes.Length < original.Data.Length / 4).IsTrue().Because($"Subset {bytes.Length} of {original.Data.Length} bytes.");
        await Assert.That(subset.NumGlyphs).IsEqualTo(original.NumGlyphs);
        await Assert.That(subset.UnitsPerEm).IsEqualTo(original.UnitsPerEm);
        await Assert.That(subset.Ascender).IsEqualTo(original.Ascender);
        var kept = TrueTypeSubsetter.Closure(original, used);
        for (var glyph = 0; glyph < original.NumGlyphs; glyph++)
        {
            // Dropped glyphs have zero metrics, except the last long metric, whose width the glyphs after it share.
            var keepsWidth = kept.Contains((ushort)glyph) || glyph == original.NumberOfHMetrics - 1;
            await Assert.That(subset.GetAdvanceWidth(glyph)).IsEqualTo(keepsWidth ? original.GetAdvanceWidth(glyph) : 0);
            var expected = kept.Contains((ushort)glyph) ? original.GetGlyph(glyph).ToArray() : [];
            await Assert.That(subset.GetGlyph(glyph).ToArray()).IsEquivalentTo(expected, CollectionOrdering.Matching);
        }

        await AssertValidTableDirectory(bytes, ["glyf", "head", "hhea", "hmtx", "loca", "maxp"]);
    }

    [Test]
    public async Task Subset_KeepsHintingTablesWhenPresent()
    {
        var original = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        var bytes = TrueTypeSubsetter.Subset(original, [original.GetGlyphId('A')]);
        var expected = new[] { "cvt ", "fpgm", "prep" }.Where(tag => original.TryGetTable(tag, out _));

        var tags = await AssertValidTableDirectory(bytes, ["glyf", "head", "hhea", "hmtx", "loca", "maxp"]);
        foreach (var tag in expected)
        {
            await Assert.That(tags).Contains(tag);
        }
        await Assert.That(tags).DoesNotContain("cmap");
        await Assert.That(tags).DoesNotContain("name");
    }

    [Test]
    public async Task Subset_KeepsCompositeComponentsRecursively()
    {
        var builder = new SyntheticTrueTypeFont { LongLoca = true };
        var a = builder.Map('A');
        var unused = builder.Map('U');
        var inner = builder.AddUnmapped();
        var middle = builder.MapComposite('M', inner);
        var outer = builder.MapComposite('O', a, middle);
        var original = TrueTypeFile.Parse(builder.Build());

        var subset = TrueTypeFile.Parse(TrueTypeSubsetter.Subset(original, [outer]), requireCharacterMap: false);

        await Assert.That(TrueTypeSubsetter.Closure(original, [outer]).Select(glyph => (int)glyph)).IsEquivalentTo(new int[] { 0, a, inner, middle, outer }, CollectionOrdering.Matching);
        await Assert.That(subset.IndexToLocFormat).IsEqualTo(0);
        await Assert.That(subset.GetGlyph(unused).ToArray()).IsEmpty();
        foreach (var glyph in new[] { 0, a, inner, middle, outer })
        {
            await Assert.That(subset.GetGlyph(glyph).ToArray()).IsEquivalentTo(original.GetGlyph(glyph).ToArray(), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Subset_DependsOnTheGlyphSetOnly()
    {
        var original = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        ushort[] glyphs = [original.GetGlyphId('b'), original.GetGlyphId('a'), original.GetGlyphId('b')];
        ushort[] reordered = [original.GetGlyphId('a'), original.GetGlyphId('b')];

        await Assert.That(TrueTypeSubsetter.Subset(original, reordered)).IsEquivalentTo(TrueTypeSubsetter.Subset(original, glyphs), CollectionOrdering.Matching);
        var tag = TrueTypeSubsetter.SubsetTag(TrueTypeSubsetter.Subset(original, glyphs));
        await Assert.That(tag).Matches("^[A-Z]{6}$");
        await Assert.That(TrueTypeSubsetter.SubsetTag(TrueTypeSubsetter.Subset(original, reordered))).IsEqualTo(tag);
        await Assert.That(TrueTypeSubsetter.SubsetTag(TrueTypeSubsetter.Subset(original, [original.GetGlyphId('c')]))).IsNotEqualTo(tag);
    }

    [Test]
    public async Task SubsetTag_DiffersBetweenFacesWithTheSameGlyphSet()
    {
        // Lato-Regular and Lato-Bold have the same glyph order: the same glyph ids are different outlines.
        var regular = TrueTypeFile.Parse(TrueTypeFileTests.Lato());
        var bold = TrueTypeFile.Parse(TrueTypeFileTests.Lato("Lato-Bold.ttf"));
        ushort[] glyphs = [regular.GetGlyphId('a'), regular.GetGlyphId('b')];
        await Assert.That(new[] { bold.GetGlyphId('a'), bold.GetGlyphId('b') }).IsEquivalentTo(glyphs, CollectionOrdering.Matching);

        var regularTag = await Assert.That(BaseFontTags(PdfType0FontTests.WriteDocument(regular, ["ab"]))).HasSingleItem();
        var boldTag = await Assert.That(BaseFontTags(PdfType0FontTests.WriteDocument(bold, ["ab"]))).HasSingleItem();

        await Assert.That(boldTag).IsNotEqualTo(regularTag);
        await Assert.That(await Assert.That(BaseFontTags(PdfType0FontTests.WriteDocument(regular, ["ba"]))).HasSingleItem()).IsEqualTo(regularTag);
    }

    private static IEnumerable<string> BaseFontTags(byte[] pdf)
    {
        return System.Text.RegularExpressions.Regex
            .Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/BaseFont /([A-Z]{6})\+")
            .Select(match => match.Groups[1].Value)
            .Distinct();
    }

    [Test]
    public void Subset_GlyphOutsideTheFont_IsRejected()
    {
        var original = TrueTypeFile.Parse(new SyntheticTrueTypeFont().Build());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TrueTypeSubsetter.Subset(original, [5]));
    }

    /// <summary>Checks the directory (sorted, search fields), every table checksum and the whole-font checksum.</summary>
    private static async Task<List<string>> AssertValidTableDirectory(byte[] font, string[] required)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var searchRange = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(6));
        var entrySelector = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(8));
        var rangeShift = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(10));
        await Assert.That(searchRange).IsEqualTo(16 << entrySelector);
        await Assert.That(searchRange <= count * 16 && searchRange * 2 > count * 16).IsTrue();
        await Assert.That(rangeShift).IsEqualTo((count * 16) - searchRange);

        var tags = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var record = 12 + (16 * i);
            var tag = Encoding.ASCII.GetString(font, record, 4);
            var checksum = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 4));
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            await Assert.That(offset % 4).IsEqualTo(0);
            var table = font.AsSpan(offset, length).ToArray();
            if (tag == "head")
            {
                BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(8), 0);
            }

            await Assert.That(checksum).IsEqualTo(TrueTypeSubsetter.Checksum(table));
            tags.Add(tag);
        }

        await Assert.That(tags).IsEquivalentTo(tags.Order(StringComparer.Ordinal), CollectionOrdering.Matching);
        foreach (var tag in required)
        {
            await Assert.That(tags).Contains(tag);
        }
        await Assert.That(TrueTypeSubsetter.Checksum(font)).IsEqualTo(0xB1B0AFBA);
        return tags;
    }
}
