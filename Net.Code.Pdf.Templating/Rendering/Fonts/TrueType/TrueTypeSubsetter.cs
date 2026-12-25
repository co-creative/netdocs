using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// Subsets a TrueType font for embedding as a CIDFontType2 with an identity CID-to-GID map: glyph ids stay the same,
/// the used glyphs (plus glyph 0 and every composite component) keep their outlines, all other glyphs become empty.
/// The subset holds <c>head</c>, <c>hhea</c>, <c>hmtx</c>, <c>maxp</c>, <c>loca</c>, <c>glyf</c> and, when present,
/// <c>cvt </c>, <c>fpgm</c> and <c>prep</c> (the hinting program); every other table is dropped. Tables are 4-byte
/// aligned with correct checksums, and <c>head.checkSumAdjustment</c> is recomputed. The metrics of dropped glyphs
/// are zero. The output depends only on the
/// font and the set of glyphs, never on the order they were used in.
/// </summary>
internal static class TrueTypeSubsetter
{
    private const uint TrueTypeVersion = 0x00010000;

    private static readonly string[] CopiedTables = ["cvt ", "fpgm", "hhea", "maxp", "prep"];

    /// <summary>The glyphs to keep: glyph 0, <paramref name="glyphIds"/> and their composite components, sorted.</summary>
    public static SortedSet<ushort> Closure(TrueTypeFile font, IEnumerable<ushort> glyphIds)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(glyphIds);

        var kept = new SortedSet<ushort>();
        var pending = new Stack<ushort>(glyphIds);
        pending.Push(0);
        while (pending.Count != 0)
        {
            var glyph = pending.Pop();
            if (glyph >= font.NumGlyphs)
            {
                throw new ArgumentOutOfRangeException(nameof(glyphIds), glyph, $"The font has {font.NumGlyphs} glyphs.");
            }

            // Each glyph is expanded once, so a composite that refers to itself cannot loop.
            if (!kept.Add(glyph))
            {
                continue;
            }

            foreach (var component in font.GetComponents(glyph))
            {
                if (!kept.Contains(component))
                {
                    pending.Push(component);
                }
            }
        }

        return kept;
    }

    /// <summary>
    /// Six upper-case letters derived from the subset font program (<see cref="Subset"/>), e.g. <c>QWERTY</c> in
    /// <c>QWERTY+Lato-Regular</c>. The program depends on the font and the glyph set, so two faces with the same glyph
    /// set (regular and bold) get different tags, and the same font and glyphs always get the same tag.
    /// </summary>
    public static string SubsetTag(ReadOnlySpan<byte> subsetProgram)
    {
        var hash = SHA256.HashData(subsetProgram);
        var tag = new char[6];
        for (var i = 0; i < tag.Length; i++)
        {
            tag[i] = (char)('A' + (hash[i] % 26));
        }

        return new string(tag);
    }

    /// <summary>Writes the subset font holding <paramref name="glyphIds"/> (see <see cref="Closure"/>).</summary>
    public static byte[] Subset(TrueTypeFile font, IEnumerable<ushort> glyphIds)
    {
        var kept = Closure(font, glyphIds);

        var glyf = new MemoryStream();
        var offsets = new uint[font.NumGlyphs + 1];
        for (var glyph = 0; glyph < font.NumGlyphs; glyph++)
        {
            offsets[glyph] = (uint)glyf.Length;
            if (kept.Contains((ushort)glyph))
            {
                glyf.Write(font.GetGlyph(glyph));
                while (glyf.Length % 4 != 0)
                {
                    glyf.WriteByte(0);
                }
            }
        }

        offsets[font.NumGlyphs] = (uint)glyf.Length;
        var shortLoca = glyf.Length <= 0x1FFFE;
        var loca = new byte[(font.NumGlyphs + 1) * (shortLoca ? 2 : 4)];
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

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["glyf"] = glyf.ToArray(),
            ["head"] = head,
            ["hmtx"] = HorizontalMetrics(font, kept),
            ["loca"] = loca,
        };
        foreach (var tag in CopiedTables)
        {
            if (font.TryGetTable(tag, out var table))
            {
                tables[tag] = table.ToArray();
            }
        }

        return Finish(tables);
    }

    /// <summary>Writes the font and sets the checksum in its <c>head</c> table.</summary>
    internal static byte[] Finish(SortedDictionary<string, byte[]> tables, uint version = TrueTypeVersion)
    {
        BinaryPrimitives.WriteUInt32BigEndian(tables["head"].AsSpan(8), 0);
        var output = WriteFont(tables, version);
        var headOffset = TableOffset(output, "head");
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(headOffset + 8), unchecked(0xB1B0AFBA - Checksum(output)));
        return output;
    }

    /// <summary>
    /// The <c>hmtx</c> table with the metrics of every glyph that isn't kept set to zero, so the table compresses to
    /// almost nothing. The last long metric stays: its advance width also applies to the glyphs after it.
    /// </summary>
    internal static byte[] HorizontalMetrics(TrueTypeFile font, SortedSet<ushort> kept)
    {
        font.TryGetTable("hmtx", out var original);
        var hmtx = original.ToArray();
        var lastLongMetric = font.NumberOfHMetrics - 1;
        for (var glyph = 0; glyph < font.NumGlyphs; glyph++)
        {
            if (kept.Contains((ushort)glyph) || glyph == lastLongMetric)
            {
                continue;
            }

            var (offset, length) = glyph < font.NumberOfHMetrics
                ? (glyph * 4, 4)
                : ((font.NumberOfHMetrics * 4) + ((glyph - font.NumberOfHMetrics) * 2), 2);
            if (offset + length <= hmtx.Length)
            {
                hmtx.AsSpan(offset, length).Clear();
            }
        }

        return hmtx;
    }

    /// <summary>The TrueType checksum: the sum of big-endian 32-bit words, the last one zero-padded.</summary>
    public static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        var i = 0;
        for (; i + 4 <= data.Length; i += 4)
        {
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(data[i..]));
        }

        if (i < data.Length)
        {
            Span<byte> last = stackalloc byte[4];
            last.Clear();
            data[i..].CopyTo(last);
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(last));
        }

        return sum;
    }

    private static byte[] WriteFont(SortedDictionary<string, byte[]> tables, uint version)
    {
        var count = tables.Count;
        var header = 12 + (16 * count);
        var size = header + tables.Values.Sum(table => (table.Length + 3) & ~3);
        var output = new byte[size];

        var entrySelector = (int)Math.Floor(Math.Log2(count));
        var searchRange = (1 << entrySelector) * 16;
        BinaryPrimitives.WriteUInt32BigEndian(output, version);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(6), (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(8), (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(10), (ushort)((count * 16) - searchRange));

        var position = header;
        var record = 12;
        foreach (var (tag, data) in tables)
        {
            Encoding.ASCII.GetBytes(tag, output.AsSpan(record, 4));
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(record + 4), Checksum(data));
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(record + 8), (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(record + 12), (uint)data.Length);
            data.CopyTo(output, position);
            position += (data.Length + 3) & ~3;
            record += 16;
        }

        return output;
    }

    private static int TableOffset(byte[] font, string tag)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = 12 + (16 * i);
            if (font.AsSpan(record, 4).SequenceEqual(Encoding.ASCII.GetBytes(tag)))
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            }
        }

        throw new InvalidOperationException($"The subset has no '{tag}' table.");
    }
}
