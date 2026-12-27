using System.Buffers.Binary;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// Subsets a font for a browser (<c>@font-face</c> in an SVG page), unlike <see cref="TrueTypeSubsetter"/>,
/// which keeps glyph ids for the PDF. Only the glyphs of the given code points (plus glyph 0 and composite components)
/// are kept and renumbered in their original order; hinting is dropped (the instructions in the glyphs and the
/// <c>cvt </c>, <c>fpgm</c> and <c>prep</c> tables) because a review page doesn't need it and it is most of a small
/// subset. A browser needs what the PDF doesn't: a <c>cmap</c> (format 4, plus format 12 for characters outside the
/// BMP), a <c>kern</c> table with the kerning between those characters (the layout measured with it), a <c>name</c> table with the given family name, a format 3 <c>post</c> and the original <c>OS/2</c>.
/// A font with CFF outlines keeps its glyph ids. The output depends only on the font, the set of code points and the family name.
/// </summary>
internal static class WebFontSubsetter
{
    private const ushort ArgsAreWords = 0x0001;
    private const ushort WeHaveAScale = 0x0008;
    private const ushort MoreComponents = 0x0020;
    private const ushort WeHaveAnXAndYScale = 0x0040;
    private const ushort WeHaveATwoByTwo = 0x0080;
    private const ushort WeHaveInstructions = 0x0100;

    public static byte[] Subset(TrueTypeFile font, IEnumerable<int> codePoints, string familyName)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(codePoints);
        ArgumentNullException.ThrowIfNull(familyName);

        var glyphByCodePoint = new SortedDictionary<int, ushort>();
        foreach (var codePoint in codePoints)
        {
            var glyph = font.GetGlyphId(codePoint);
            if (glyph != 0)
            {
                glyphByCodePoint[codePoint] = glyph;
            }
        }

        if (font.IsCff)
        {
            return SubsetCff(font, glyphByCodePoint, familyName);
        }

        var kept = TrueTypeSubsetter.Closure(font, glyphByCodePoint.Values);
        var newIds = new Dictionary<ushort, ushort>();
        foreach (var glyph in kept)
        {
            newIds[glyph] = (ushort)newIds.Count;
        }

        var count = kept.Count;
        var glyf = new MemoryStream();
        var offsets = new uint[count + 1];
        var index = 0;
        foreach (var glyph in kept)
        {
            offsets[index++] = (uint)glyf.Length;
            glyf.Write(WithoutInstructions(font.GetGlyph(glyph), newIds));
            while (glyf.Length % 4 != 0)
            {
                glyf.WriteByte(0);
            }
        }

        offsets[count] = (uint)glyf.Length;
        var shortLoca = glyf.Length <= 0x1FFFE;
        var loca = new byte[(count + 1) * (shortLoca ? 2 : 4)];
        for (var i = 0; i < offsets.Length; i++)
        {
            if (shortLoca)
            {
                BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(i * 2), (ushort)(offsets[i] / 2));
            }
            else
            {
                BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(i * 4), offsets[i]);
            }
        }

        font.TryGetTable("head", out var originalHead);
        var head = originalHead.ToArray();
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), (short)(shortLoca ? 0 : 1));

        font.TryGetTable("hhea", out var originalHhea);
        var hhea = originalHhea.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), (ushort)count);

        font.TryGetTable("maxp", out var originalMaxp);
        var maxp = originalMaxp.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)count);
        if (maxp.Length >= 32)
        {
            // No hinting is left: no zones, twilight points, storage, functions, instruction defs or instructions.
            maxp.AsSpan(14, 14).Clear();
            BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(14), 1);
        }

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["cmap"] = CharacterMap(glyphByCodePoint, newIds),
            ["glyf"] = glyf.ToArray(),
            ["head"] = head,
            ["hhea"] = hhea,
            ["hmtx"] = HorizontalMetrics(font, kept),
            ["loca"] = loca,
            ["maxp"] = maxp,
            ["name"] = Names(familyName),
            ["post"] = PostScript(font),
        };
        if (font.TryGetTable("OS/2", out var os2))
        {
            tables["OS/2"] = os2.ToArray();
        }

        AddKerning(tables, font, glyphByCodePoint, newIds);
        return TrueTypeSubsetter.Finish(tables);
    }

    // CFF outlines keep their glyph ids, as in the PDF (CffSubsetter); the whole font when it can't be subset.
    private static byte[] SubsetCff(TrueTypeFile font, SortedDictionary<int, ushort> glyphByCodePoint, string familyName)
    {
        var kept = new SortedSet<ushort>(glyphByCodePoint.Values) { 0 };
        if (CffSubsetter.Tables(font, kept) is not { } tables)
        {
            return font.Data.ToArray();
        }

        var sameIds = kept.ToDictionary(glyph => glyph);
        tables["cmap"] = CharacterMap(glyphByCodePoint, sameIds);
        AddKerning(tables, font, glyphByCodePoint, sameIds);
        tables["name"] = Names(familyName);
        tables["post"] = PostScript(font);
        if (font.TryGetTable("OS/2", out var os2))
        {
            tables["OS/2"] = os2.ToArray();
        }

        return TrueTypeSubsetter.Finish(tables, TrueTypeFile.CffVersion);
    }

    // A simple glyph without its instructions; a composite with renumbered components and no instructions.
    private static byte[] WithoutInstructions(ReadOnlySpan<byte> glyph, Dictionary<ushort, ushort> newIds)
    {
        if (glyph.Length == 0)
        {
            return [];
        }

        var contours = BinaryPrimitives.ReadInt16BigEndian(glyph);
        if (contours >= 0)
        {
            var instructionsAt = 10 + (2 * contours);
            var instructionLength = BinaryPrimitives.ReadUInt16BigEndian(glyph[instructionsAt..]);
            var result = new byte[glyph.Length - instructionLength];
            glyph[..instructionsAt].CopyTo(result);
            glyph[(instructionsAt + 2 + instructionLength)..].CopyTo(result.AsSpan(instructionsAt + 2));
            return result;
        }

        var composite = glyph.ToArray();
        var offset = 10;
        ushort flags;
        do
        {
            flags = BinaryPrimitives.ReadUInt16BigEndian(composite.AsSpan(offset));
            var component = BinaryPrimitives.ReadUInt16BigEndian(composite.AsSpan(offset + 2));
            BinaryPrimitives.WriteUInt16BigEndian(composite.AsSpan(offset), (ushort)(flags & ~WeHaveInstructions));
            BinaryPrimitives.WriteUInt16BigEndian(composite.AsSpan(offset + 2), newIds[component]);
            offset += 4 + ((flags & ArgsAreWords) != 0 ? 4 : 2);
            if ((flags & WeHaveAScale) != 0)
            {
                offset += 2;
            }
            else if ((flags & WeHaveAnXAndYScale) != 0)
            {
                offset += 4;
            }
            else if ((flags & WeHaveATwoByTwo) != 0)
            {
                offset += 8;
            }
        }
        while ((flags & MoreComponents) != 0);

        return composite[..offset];
    }

    // One long metric (advance width, left side bearing) per kept glyph.
    private static byte[] HorizontalMetrics(TrueTypeFile font, SortedSet<ushort> kept)
    {
        font.TryGetTable("hmtx", out var original);
        var hmtx = original.Span;
        var result = new byte[kept.Count * 4];
        var index = 0;
        foreach (var glyph in kept)
        {
            var bearingAt = glyph < font.NumberOfHMetrics
                ? (glyph * 4) + 2
                : (font.NumberOfHMetrics * 4) + ((glyph - font.NumberOfHMetrics) * 2);
            var bearing = bearingAt + 2 <= hmtx.Length ? BinaryPrimitives.ReadInt16BigEndian(hmtx[bearingAt..]) : (short)0;
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(index * 4), font.GetAdvanceWidth(glyph));
            BinaryPrimitives.WriteInt16BigEndian(result.AsSpan((index * 4) + 2), bearing);
            index++;
        }

        return result;
    }

    // Format 4 (Windows Unicode BMP) for the BMP code points and, when there are others, format 12 (full Unicode).
    private static byte[] CharacterMap(SortedDictionary<int, ushort> glyphByCodePoint, Dictionary<ushort, ushort> newIds)
    {
        var mapped = glyphByCodePoint.Select(pair => (CodePoint: pair.Key, Glyph: newIds[pair.Value])).ToArray();
        var format4 = Format4(mapped.Where(pair => pair.CodePoint <= 0xFFFF).ToArray());
        var format12 = mapped.Any(pair => pair.CodePoint > 0xFFFF) ? Format12(mapped) : null;

        var subtables = format12 is null ? 1 : 2;
        var header = 4 + (8 * subtables);
        var result = new byte[header + format4.Length + (format12?.Length ?? 0)];
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(2), (ushort)subtables);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(8), (uint)header);
        format4.CopyTo(result, header);
        if (format12 is not null)
        {
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(12), 3);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(14), 10);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(16), (uint)(header + format4.Length));
            format12.CopyTo(result, header + format4.Length);
        }

        return result;
    }

    private static byte[] Format4((int CodePoint, ushort Glyph)[] mapped)
    {
        // Runs of consecutive code points with consecutive glyphs share a segment (one idDelta); 0xFFFF ends the table.
        var segments = new List<(int Start, int End, int Delta)>();
        foreach (var (codePoint, glyph) in mapped)
        {
            var delta = glyph - codePoint;
            if (segments.Count > 0 && segments[^1].End == codePoint - 1 && segments[^1].Delta == delta)
            {
                segments[^1] = (segments[^1].Start, codePoint, delta);
            }
            else
            {
                segments.Add((codePoint, codePoint, delta));
            }
        }

        segments.Add((0xFFFF, 0xFFFF, 1));
        var segCount = segments.Count;
        var length = 16 + (8 * segCount);
        var result = new byte[length];
        var entrySelector = (int)Math.Floor(Math.Log2(segCount));
        var searchRange = 2 * (1 << entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(2), (ushort)length);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(6), (ushort)(segCount * 2));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(8), (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(10), (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(12), (ushort)((segCount * 2) - searchRange));
        var ends = 14;
        var starts = ends + (2 * segCount) + 2;
        var deltas = starts + (2 * segCount);
        for (var i = 0; i < segCount; i++)
        {
            var (start, end, delta) = segments[i];
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(ends + (2 * i)), (ushort)end);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(starts + (2 * i)), (ushort)start);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(deltas + (2 * i)), unchecked((ushort)delta));
        }

        // idRangeOffset stays zero for every segment.
        return result;
    }

    private static byte[] Format12((int CodePoint, ushort Glyph)[] mapped)
    {
        var groups = new List<(int Start, int End, int Glyph)>();
        foreach (var (codePoint, glyph) in mapped)
        {
            if (groups.Count > 0 && groups[^1].End == codePoint - 1 && groups[^1].Glyph + (codePoint - groups[^1].Start) == glyph)
            {
                groups[^1] = (groups[^1].Start, codePoint, groups[^1].Glyph);
            }
            else
            {
                groups.Add((codePoint, codePoint, glyph));
            }
        }

        var result = new byte[16 + (12 * groups.Count)];
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(0), 12);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(4), (uint)result.Length);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(12), (uint)groups.Count);
        for (var i = 0; i < groups.Count; i++)
        {
            var at = 16 + (12 * i);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(at), (uint)groups[i].Start);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(at + 4), (uint)groups[i].End);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(at + 8), (uint)groups[i].Glyph);
        }

        return result;
    }

    // One horizontal format 0 subtable with every pair of the characters that kerns; no table when none does.
    private static void AddKerning(
        IDictionary<string, byte[]> tables,
        TrueTypeFile font,
        SortedDictionary<int, ushort> glyphByCodePoint,
        Dictionary<ushort, ushort> newIds)
    {
        var pairs = new SortedDictionary<uint, short>();
        foreach (var (left, leftGlyph) in glyphByCodePoint)
        {
            foreach (var (right, rightGlyph) in glyphByCodePoint)
            {
                if (font.GetKerning(left, right) is var value and not 0)
                {
                    pairs.TryAdd(((uint)newIds[leftGlyph] << 16) | newIds[rightGlyph], value);
                }
            }
        }

        // The subtable's length is a 16-bit number.
        const int header = 18, subtableHeader = 14, pairSize = 6;
        var count = Math.Min(pairs.Count, (ushort.MaxValue - subtableHeader) / pairSize);
        if (count == 0)
        {
            return;
        }

        var result = new byte[header + (count * pairSize)];
        var entrySelector = (int)Math.Floor(Math.Log2(count));
        var searchRange = pairSize * (1 << entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(6), (ushort)(subtableHeader + (count * pairSize)));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(10), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(12), (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(14), (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(16), (ushort)((count * pairSize) - searchRange));
        var at = header;
        foreach (var (pair, value) in pairs.Take(count))
        {
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(at), pair);
            BinaryPrimitives.WriteInt16BigEndian(result.AsSpan(at + 4), value);
            at += pairSize;
        }

        tables["kern"] = result;
    }

    // Family, subfamily, full name and PostScript name, for Windows (UTF-16BE, en-US).
    private static byte[] Names(string familyName)
    {
        string[] values = [familyName, "Regular", familyName, familyName];
        ushort[] ids = [1, 2, 4, 6];
        var strings = values.Select(Encoding.BigEndianUnicode.GetBytes).ToArray();
        var storage = 6 + (12 * ids.Length);
        var result = new byte[storage + strings.Sum(bytes => bytes.Length)];
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(2), (ushort)ids.Length);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)storage);
        var offset = 0;
        for (var i = 0; i < ids.Length; i++)
        {
            var record = 6 + (12 * i);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(record), 3);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(record + 2), 1);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(record + 4), 0x0409);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(record + 6), ids[i]);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(record + 8), (ushort)strings[i].Length);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(record + 10), (ushort)offset);
            strings[i].CopyTo(result, storage + offset);
            offset += strings[i].Length;
        }

        return result;
    }

    // A format 3 post table: the original's italic angle, underline and fixed pitch, no glyph names.
    private static byte[] PostScript(TrueTypeFile font)
    {
        var result = new byte[32];
        if (font.TryGetTable("post", out var original) && original.Length >= 16)
        {
            original.Span[4..16].CopyTo(result.AsSpan(4));
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(12), font.IsFixedPitch ? 1u : 0u);
        }

        BinaryPrimitives.WriteUInt32BigEndian(result, 0x00030000);
        return result;
    }
}
