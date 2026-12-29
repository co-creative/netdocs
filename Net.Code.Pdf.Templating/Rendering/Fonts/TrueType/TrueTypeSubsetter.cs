using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Net.Code.Pdf.Templating.IO;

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

    private static readonly string[] CopiedTables = ["cvt ", "fpgm", "head", "hhea", "hmtx", "maxp", "prep"];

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
    /// Six upper-case letters derived from the subset font program (<see cref="Subset(TrueTypeFile, IEnumerable{ushort})"/>), e.g. <c>QWERTY</c> in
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

    /// <summary>The subset font holding <paramref name="glyphIds"/> (see <see cref="Closure"/>).</summary>
    public static byte[] Subset(TrueTypeFile font, IEnumerable<ushort> glyphIds)
    {
        using var output = new ReusedBuffer();
        Subset(font, glyphIds, output);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes the subset font to <paramref name="output"/>: every table straight to its place, without a copy.</summary>
    public static void Subset(TrueTypeFile font, IEnumerable<ushort> glyphIds, ReusedBuffer output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var kept = Closure(font, glyphIds);

        var glyfLength = 0;
        foreach (var glyph in kept)
        {
            glyfLength += Padded(font.GetGlyph(glyph).Length);
        }

        var shortLoca = glyfLength <= 0x1FFFE;
        var tables = new List<(string Tag, int Length)>
        {
            ("glyf", glyfLength),
            ("loca", (font.NumGlyphs + 1) * (shortLoca ? 2 : 4)),
        };
        foreach (var tag in CopiedTables)
        {
            if (font.TryGetTable(tag, out var table))
            {
                tables.Add((tag, table.Length));
            }
        }

        tables.Sort((left, right) => string.CompareOrdinal(left.Tag, right.Tag));

        var size = SizeOf(tables);
        var data = output.GetSpan(size)[..size];
        data.Clear();
        var position = HeaderSize(tables.Count);
        foreach (var (tag, length) in tables)
        {
            var target = data.Slice(position, length);
            position += Padded(length);
            if (tag == "glyf")
            {
                WriteGlyphs(font, kept, target);
                continue;
            }

            if (tag == "loca")
            {
                WriteGlyphOffsets(font, kept, target, shortLoca);
                continue;
            }

            font.TryGetTable(tag, out var original);
            original.Span.CopyTo(target);
            if (tag == "head")
            {
                BinaryPrimitives.WriteInt16BigEndian(target[50..], (short)(shortLoca ? 0 : 1));
            }
            else if (tag == "hmtx")
            {
                ClearMetrics(font, kept, target);
            }
        }

        WriteDirectory(data, tables, TrueTypeVersion);
        output.Advance(size);
    }

    private static void WriteGlyphs(TrueTypeFile font, SortedSet<ushort> kept, Span<byte> glyf)
    {
        var offset = 0;
        foreach (var glyph in kept)
        {
            var outline = font.GetGlyph(glyph);
            outline.CopyTo(glyf[offset..]);
            offset += Padded(outline.Length);
        }
    }

    private static void WriteGlyphOffsets(TrueTypeFile font, SortedSet<ushort> kept, Span<byte> loca, bool isShort)
    {
        var offset = 0;
        for (var glyph = 0; glyph <= font.NumGlyphs; glyph++)
        {
            if (isShort)
            {
                BinaryPrimitives.WriteUInt16BigEndian(loca[(glyph * 2)..], (ushort)(offset / 2));
            }
            else
            {
                BinaryPrimitives.WriteUInt32BigEndian(loca[(glyph * 4)..], (uint)offset);
            }

            if (glyph < font.NumGlyphs && kept.Contains((ushort)glyph))
            {
                offset += Padded(font.GetGlyph(glyph).Length);
            }
        }
    }

    /// <summary>Writes the font and sets the checksum in its <c>head</c> table.</summary>
    internal static byte[] Finish(SortedDictionary<string, byte[]> tables, uint version = TrueTypeVersion)
    {
        var directory = tables.Select(table => (table.Key, table.Value.Length)).ToList();
        var output = new byte[SizeOf(directory)];
        var position = HeaderSize(directory.Count);
        foreach (var data in tables.Values)
        {
            data.CopyTo(output, position);
            position += Padded(data.Length);
        }

        WriteDirectory(output, directory, version);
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
        ClearMetrics(font, kept, hmtx);
        return hmtx;
    }

    private static void ClearMetrics(TrueTypeFile font, SortedSet<ushort> kept, Span<byte> hmtx)
    {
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
                hmtx.Slice(offset, length).Clear();
            }
        }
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

    // Every table starts at a multiple of four bytes.
    private static int Padded(int length) => (length + 3) & ~3;

    private static int HeaderSize(int tables) => 12 + (16 * tables);

    private static int SizeOf(List<(string Tag, int Length)> tables) => HeaderSize(tables.Count) + tables.Sum(table => Padded(table.Length));

    /// <summary>
    /// Writes the header and the table directory of a font whose tables are in place, in this order, and the checksums: of
    /// every table, with <c>checkSumAdjustment</c> in <c>head</c> as 0, and there of the whole font.
    /// </summary>
    private static void WriteDirectory(Span<byte> font, List<(string Tag, int Length)> tables, uint version)
    {
        var entrySelector = (int)Math.Floor(Math.Log2(tables.Count));
        var searchRange = (1 << entrySelector) * 16;
        BinaryPrimitives.WriteUInt32BigEndian(font, version);
        BinaryPrimitives.WriteUInt16BigEndian(font[4..], (ushort)tables.Count);
        BinaryPrimitives.WriteUInt16BigEndian(font[6..], (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(font[8..], (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(font[10..], (ushort)((tables.Count * 16) - searchRange));

        var position = HeaderSize(tables.Count);
        var record = 12;
        var head = 0;
        foreach (var (tag, length) in tables)
        {
            var table = font.Slice(position, length);
            if (tag == "head")
            {
                head = position;
                BinaryPrimitives.WriteUInt32BigEndian(table[8..], 0);
            }

            Encoding.ASCII.GetBytes(tag, font.Slice(record, 4));
            BinaryPrimitives.WriteUInt32BigEndian(font[(record + 4)..], Checksum(table));
            BinaryPrimitives.WriteUInt32BigEndian(font[(record + 8)..], (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(font[(record + 12)..], (uint)length);
            position += Padded(length);
            record += 16;
        }

        BinaryPrimitives.WriteUInt32BigEndian(font[(head + 8)..], unchecked(0xB1B0AFBA - Checksum(font)));
    }
}
