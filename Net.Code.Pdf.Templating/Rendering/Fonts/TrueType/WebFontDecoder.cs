using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// Unpacks a web font to the plain OpenType file it was made from, so it is read and embedded like any font: WOFF
/// (tables compressed with zlib) and WOFF2 (one Brotli stream, with the <c>glyf</c>/<c>loca</c> and <c>hmtx</c>
/// transforms reversed, as the W3C WOFF2 specification describes). Any other data is returned as it is. The output
/// depends only on the input. WOFF2 needs Brotli, which .NET doesn't offer in the browser.
/// </summary>
internal static class WebFontDecoder
{
    private const uint WoffSignature = 0x774F4646; // 'wOFF'
    private const uint Woff2Signature = 0x774F4632; // 'wOF2'
    private const uint CollectionFlavor = 0x74746366; // 'ttcf'

    /// <summary>Whether <paramref name="data"/> is a WOFF or WOFF2 file.</summary>
    public static bool IsWebFont(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(data) is WoffSignature or Woff2Signature;

    /// <summary>Whether <paramref name="data"/> is a WOFF2 file.</summary>
    public static bool IsWoff2(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(data) == Woff2Signature;

    /// <summary>Whether this runtime can unpack WOFF2 (it needs Brotli, which the browser lacks).</summary>
    public static bool CanDecodeWoff2 => !OperatingSystem.IsBrowser();

    /// <summary>
    /// The OpenType file inside a WOFF or WOFF2 file, or <paramref name="data"/> itself for anything else; throws
    /// <see cref="InvalidDataException"/> for a damaged web font or a collection.
    /// </summary>
    public static byte[] Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Length < 4)
        {
            return data;
        }

        try
        {
            return BinaryPrimitives.ReadUInt32BigEndian(data) switch
            {
                WoffSignature => DecodeWoff(data),
                Woff2Signature => DecodeWoff2(data),
                _ => data,
            };
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("The web font is truncated or damaged.", ex);
        }
    }

    private static byte[] DecodeWoff(byte[] data)
    {
        var flavor = ReadUInt32(data, 4);
        CheckFlavor(flavor);
        int count = ReadUInt16(data, 12);
        var tables = new List<(uint Tag, byte[] Data)>(count);
        for (var i = 0; i < count; i++)
        {
            var entry = 44 + (i * 20);
            var tag = ReadUInt32(data, entry);
            var offset = (int)ReadUInt32(data, entry + 4);
            var compressed = (int)ReadUInt32(data, entry + 8);
            var original = (int)ReadUInt32(data, entry + 12);
            var raw = data.AsSpan(offset, compressed);
            if (compressed == original)
            {
                tables.Add((tag, raw.ToArray()));
                continue;
            }

            using var input = new MemoryStream(data, offset, compressed, writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            var table = new byte[original];
            zlib.ReadExactly(table);
            tables.Add((tag, table));
        }

        return Sfnt(flavor, tables);
    }

    private static byte[] DecodeWoff2(byte[] data)
    {
        if (OperatingSystem.IsBrowser())
        {
            throw new InvalidDataException("WOFF2 fonts can't be read in the browser, which has no Brotli decoder.");
        }

        var flavor = ReadUInt32(data, 4);
        CheckFlavor(flavor);
        int count = ReadUInt16(data, 12);
        var compressedSize = (int)ReadUInt32(data, 20);
        var position = 48;
        var directory = new List<(uint Tag, int Transform, int Length, int OriginalLength)>(count);
        for (var i = 0; i < count; i++)
        {
            var flags = data[position++];
            uint tag;
            if ((flags & 0x3F) == 0x3F)
            {
                tag = ReadUInt32(data, position);
                position += 4;
            }
            else
            {
                tag = KnownTags[flags & 0x3F];
            }

            var transform = flags >> 6;
            var original = (int)ReadBase128(data, ref position);
            var transformed = Tag(tag) is "glyf" or "loca" ? transform == 0 : transform != 0;
            var length = transformed ? (int)ReadBase128(data, ref position) : original;
            directory.Add((tag, transformed ? transform : -1, length, original));
        }

        var stream = Brotli(data.AsSpan(position, compressedSize), directory.Sum(table => (long)table.Length));
        var tables = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var offset = 0;
        foreach (var (tag, _, length, _) in directory)
        {
            tables[Tag(tag)] = stream.AsSpan(offset, length).ToArray();
            offset += length;
        }

        var transforms = directory.ToDictionary(table => Tag(table.Tag), table => table.Transform, StringComparer.Ordinal);
        short[]? xMins = null;
        if (transforms.GetValueOrDefault("glyf", -1) == 0)
        {
            var (glyf, loca, mins) = GlyfTransform.Reconstruct(tables["glyf"]);
            tables["glyf"] = glyf;
            tables["loca"] = loca;
            xMins = mins;
        }

        if (transforms.GetValueOrDefault("hmtx", -1) == 1)
        {
            if (xMins is null || !tables.TryGetValue("hhea", out var hhea) || !tables.TryGetValue("maxp", out var maxp))
            {
                throw new InvalidDataException("A transformed 'hmtx' table needs a transformed 'glyf' table, 'hhea' and 'maxp'.");
            }

            tables["hmtx"] = ReconstructHmtx(tables["hmtx"], ReadUInt16(hhea, 34), ReadUInt16(maxp, 4), xMins);
        }

        return Sfnt(flavor, directory.Select(table => (table.Tag, tables[Tag(table.Tag)])).ToList());
    }

    private static void CheckFlavor(uint flavor)
    {
        if (flavor == CollectionFlavor)
        {
            throw new InvalidDataException("The web font is a font collection; use a single font.");
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("browser")]
    private static byte[] Brotli(ReadOnlySpan<byte> compressed, long expected)
    {
        if (expected is < 0 or > int.MaxValue)
        {
            throw new InvalidDataException("The WOFF2 tables are too large.");
        }

        var output = new byte[expected];
        using var decoder = new BrotliDecoder();
        var status = decoder.Decompress(compressed, output, out _, out var written);
        if (status != System.Buffers.OperationStatus.Done || written != expected)
        {
            throw new InvalidDataException("The WOFF2 data doesn't decompress to the size its table directory gives.");
        }

        return output;
    }

    // hmtx with the left side bearings left out where they equal the glyph's xMin (WOFF2 5.4).
    private static byte[] ReconstructHmtx(byte[] transformed, int numberOfHMetrics, int numGlyphs, short[] xMins)
    {
        var flags = transformed[0];
        var position = 1;
        var output = new byte[(numberOfHMetrics * 4) + ((numGlyphs - numberOfHMetrics) * 2)];
        var advances = new ushort[numberOfHMetrics];
        for (var i = 0; i < numberOfHMetrics; i++)
        {
            advances[i] = ReadUInt16(transformed, position);
            position += 2;
        }

        for (var i = 0; i < numberOfHMetrics; i++)
        {
            short lsb;
            if ((flags & 1) == 0)
            {
                lsb = (short)ReadUInt16(transformed, position);
                position += 2;
            }
            else
            {
                lsb = xMins[i];
            }

            BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(i * 4), advances[i]);
            BinaryPrimitives.WriteInt16BigEndian(output.AsSpan((i * 4) + 2), lsb);
        }

        for (var i = numberOfHMetrics; i < numGlyphs; i++)
        {
            short lsb;
            if ((flags & 2) == 0)
            {
                lsb = (short)ReadUInt16(transformed, position);
                position += 2;
            }
            else
            {
                lsb = xMins[i];
            }

            BinaryPrimitives.WriteInt16BigEndian(output.AsSpan((numberOfHMetrics * 4) + ((i - numberOfHMetrics) * 2)), lsb);
        }

        return output;
    }

    /// <summary>An sfnt file: the table directory (tags in ascending order, as OpenType asks), then the tables, 4-byte aligned.</summary>
    private static byte[] Sfnt(uint flavor, List<(uint Tag, byte[] Data)> tables)
    {
        tables.Sort((left, right) => left.Tag.CompareTo(right.Tag));
        var count = tables.Count;
        var power = 1;
        var log = 0;
        while (power * 2 <= count)
        {
            power *= 2;
            log++;
        }

        var size = 12 + (16 * count) + tables.Sum(table => (table.Data.Length + 3) & ~3);
        var output = new byte[size];
        BinaryPrimitives.WriteUInt32BigEndian(output, flavor);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(6), (ushort)(power * 16));
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(8), (ushort)log);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(10), (ushort)((count * 16) - (power * 16)));
        var offset = 12 + (16 * count);
        for (var i = 0; i < count; i++)
        {
            var (tag, table) = tables[i];
            var record = output.AsSpan(12 + (i * 16));
            BinaryPrimitives.WriteUInt32BigEndian(record, tag);
            BinaryPrimitives.WriteUInt32BigEndian(record[4..], Checksum(table));
            BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], (uint)table.Length);
            table.CopyTo(output.AsSpan(offset));
            offset += (table.Length + 3) & ~3;
        }

        return output;
    }

    private static uint Checksum(ReadOnlySpan<byte> table)
    {
        uint sum = 0;
        for (var i = 0; i < table.Length; i += 4)
        {
            uint word = 0;
            for (var j = 0; j < 4; j++)
            {
                word = (word << 8) | (i + j < table.Length ? table[i + j] : 0u);
            }

            sum = unchecked(sum + word);
        }

        return sum;
    }

    private static string Tag(uint tag)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, tag);
        return Encoding.Latin1.GetString(bytes);
    }

    private static uint Tag(string tag) => BinaryPrimitives.ReadUInt32BigEndian(Encoding.Latin1.GetBytes(tag));

    private static ushort ReadUInt16(byte[] data, int offset) => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2));

    private static uint ReadUInt32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4));

    // UIntBase128 (WOFF2 6.1.1): at most five bytes, seven bits each, no leading zero byte.
    private static uint ReadBase128(byte[] data, ref int position)
    {
        uint value = 0;
        for (var i = 0; i < 5; i++)
        {
            var b = data[position++];
            if (i == 0 && b == 0x80)
            {
                throw new InvalidDataException("A WOFF2 number has a leading zero byte.");
            }

            if ((value & 0xFE000000) != 0)
            {
                throw new InvalidDataException("A WOFF2 number is too large.");
            }

            value = (value << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0)
            {
                return value;
            }
        }

        throw new InvalidDataException("A WOFF2 number is longer than five bytes.");
    }

    // The tags of the WOFF2 table directory's known-table index (WOFF2 5.2).
    private static readonly uint[] KnownTags = new[]
    {
        "cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "cvt ", "fpgm", "glyf", "loca", "prep", "CFF ",
        "VORG", "EBDT", "EBLC", "gasp", "hdmx", "kern", "LTSH", "PCLT", "VDMX", "vhea", "vmtx", "BASE", "GDEF", "GPOS",
        "GSUB", "EBSC", "JSTF", "MATH", "CBDT", "CBLC", "COLR", "CPAL", "SVG ", "sbix", "acnt", "avar", "bdat", "bloc",
        "bsln", "cvar", "fdsc", "feat", "fmtx", "fvar", "gvar", "hsty", "just", "lcar", "mort", "morx", "opbd", "prop",
        "trak", "Zapf", "Silf", "Glat", "Gloc", "Feat", "Sill",
    }.Select(Tag).ToArray();

    /// <summary>The number of known tags, 63 in the specification.</summary>
    internal static int KnownTagCount => KnownTags.Length;

    /// <summary>The reverse of the WOFF2 <c>glyf</c> transform (WOFF2 5.1): the streams back to <c>glyf</c> and <c>loca</c>.</summary>
    private static class GlyfTransform
    {
        private const ushort OverlapSimple = 0x40;

        public static (byte[] Glyf, byte[] Loca, short[] XMins) Reconstruct(byte[] table)
        {
            var optionFlags = ReadUInt16(table, 2);
            int numGlyphs = ReadUInt16(table, 4);
            var indexFormat = ReadUInt16(table, 6);
            var position = 8;
            var sizes = new int[7];
            for (var i = 0; i < sizes.Length; i++)
            {
                sizes[i] = (int)ReadUInt32(table, position);
                position += 4;
            }

            var contours = new Reader(table, position, sizes[0]);
            var points = new Reader(table, contours.End, sizes[1]);
            var flags = new Reader(table, points.End, sizes[2]);
            var glyphs = new Reader(table, flags.End, sizes[3]);
            var composites = new Reader(table, glyphs.End, sizes[4]);
            var bboxBitmapLength = ((numGlyphs + 31) >> 5) << 2;
            var bboxBitmap = table.AsSpan(composites.End, bboxBitmapLength).ToArray();
            var boxes = new Reader(table, composites.End + bboxBitmapLength, sizes[5] - bboxBitmapLength);
            var instructions = new Reader(table, composites.End + sizes[5], sizes[6]);
            var overlap = (optionFlags & 1) != 0
                ? table.AsSpan(instructions.End, (numGlyphs + 7) >> 3).ToArray()
                : null;

            var glyf = new MemoryStream();
            var offsets = new int[numGlyphs + 1];
            var xMins = new short[numGlyphs];
            for (var glyph = 0; glyph < numGlyphs; glyph++)
            {
                offsets[glyph] = (int)glyf.Length;
                var explicitBox = (bboxBitmap[glyph >> 3] & (0x80 >> (glyph & 7))) != 0;
                var contourCount = (short)contours.UInt16();
                byte[] data;
                if (contourCount == 0)
                {
                    if (explicitBox)
                    {
                        throw new InvalidDataException($"Empty glyph {glyph} has a bounding box.");
                    }

                    data = [];
                }
                else if (contourCount < 0)
                {
                    if (!explicitBox)
                    {
                        throw new InvalidDataException($"Composite glyph {glyph} has no bounding box.");
                    }

                    data = Composite(contourCount, boxes, composites, glyphs, instructions);
                }
                else
                {
                    var overlapping = overlap is not null && (overlap[glyph >> 3] & (0x80 >> (glyph & 7))) != 0;
                    data = Simple(contourCount, explicitBox, overlapping, points, flags, glyphs, boxes, instructions);
                }

                if (data.Length >= 4)
                {
                    xMins[glyph] = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(2));
                }

                glyf.Write(data);
                while (glyf.Length % 4 != 0)
                {
                    glyf.WriteByte(0);
                }
            }

            offsets[numGlyphs] = (int)glyf.Length;
            byte[] loca;
            if (indexFormat == 0)
            {
                loca = new byte[(numGlyphs + 1) * 2];
                for (var i = 0; i <= numGlyphs; i++)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(i * 2), checked((ushort)(offsets[i] / 2)));
                }
            }
            else
            {
                loca = new byte[(numGlyphs + 1) * 4];
                for (var i = 0; i <= numGlyphs; i++)
                {
                    BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(i * 4), (uint)offsets[i]);
                }
            }

            return (glyf.ToArray(), loca, xMins);
        }

        private static byte[] Simple(
            short contourCount,
            bool explicitBox,
            bool overlapping,
            Reader points,
            Reader flags,
            Reader glyphs,
            Reader boxes,
            Reader instructions)
        {
            var endPoints = new ushort[contourCount];
            var total = 0;
            for (var i = 0; i < contourCount; i++)
            {
                total += points.UInt255();
                endPoints[i] = checked((ushort)(total - 1));
            }

            var onCurve = new bool[total];
            var xs = new int[total];
            var ys = new int[total];
            int x = 0, y = 0;
            for (var i = 0; i < total; i++)
            {
                var flag = flags.Byte();
                onCurve[i] = (flag & 0x80) == 0;
                var (dx, dy) = Triplet(flag & 0x7F, glyphs);
                x += dx;
                y += dy;
                xs[i] = x;
                ys[i] = y;
            }

            var instructionLength = glyphs.UInt255();
            var program = instructions.Bytes(instructionLength);
            short xMin, yMin, xMax, yMax;
            if (explicitBox)
            {
                (xMin, yMin, xMax, yMax) = ((short)boxes.UInt16(), (short)boxes.UInt16(), (short)boxes.UInt16(), (short)boxes.UInt16());
            }
            else
            {
                (xMin, yMin, xMax, yMax) = total == 0
                    ? ((short)0, (short)0, (short)0, (short)0)
                    : ((short)xs.Min(), (short)ys.Min(), (short)xs.Max(), (short)ys.Max());
            }

            // Plain encoding: every coordinate as a 16-bit delta, one flag byte per point.
            var output = new MemoryStream();
            WriteInt16(output, contourCount);
            WriteInt16(output, xMin);
            WriteInt16(output, yMin);
            WriteInt16(output, xMax);
            WriteInt16(output, yMax);
            foreach (var end in endPoints)
            {
                WriteInt16(output, (short)end);
            }

            WriteInt16(output, (short)instructionLength);
            output.Write(program);
            for (var i = 0; i < total; i++)
            {
                output.WriteByte((byte)((onCurve[i] ? 1 : 0) | (i == 0 && overlapping ? OverlapSimple : 0)));
            }

            int previousX = 0, previousY = 0;
            foreach (var value in xs)
            {
                WriteInt16(output, checked((short)(value - previousX)));
                previousX = value;
            }

            foreach (var value in ys)
            {
                WriteInt16(output, checked((short)(value - previousY)));
                previousY = value;
            }

            return output.ToArray();
        }

        private static byte[] Composite(short contourCount, Reader boxes, Reader composites, Reader glyphs, Reader instructions)
        {
            const ushort argsAreWords = 0x0001, haveScale = 0x0008, moreComponents = 0x0020, haveXYScale = 0x0040,
                haveTwoByTwo = 0x0080, haveInstructions = 0x0100;
            var output = new MemoryStream();
            WriteInt16(output, contourCount);
            for (var i = 0; i < 4; i++)
            {
                WriteInt16(output, (short)boxes.UInt16());
            }

            ushort componentFlags;
            var withInstructions = false;
            do
            {
                componentFlags = composites.UInt16();
                withInstructions |= (componentFlags & haveInstructions) != 0;
                var length = 2 + ((componentFlags & argsAreWords) != 0 ? 4 : 2) +
                    ((componentFlags & haveScale) != 0 ? 2 : (componentFlags & haveXYScale) != 0 ? 4 : (componentFlags & haveTwoByTwo) != 0 ? 8 : 0);
                WriteInt16(output, (short)componentFlags);
                output.Write(composites.Bytes(length));
            }
            while ((componentFlags & moreComponents) != 0);

            if (withInstructions)
            {
                var length = glyphs.UInt255();
                WriteInt16(output, (short)length);
                output.Write(instructions.Bytes(length));
            }

            return output.ToArray();
        }

        // A point's delta from its flag and the bytes after it in the glyph stream (WOFF2 5.2, triplet encoding).
        private static (int Dx, int Dy) Triplet(int flag, Reader data)
        {
            static int WithSign(int flag, int value) => (flag & 1) != 0 ? value : -value;

            if (flag < 10)
            {
                return (0, WithSign(flag, ((flag & 14) << 7) + data.Byte()));
            }

            if (flag < 20)
            {
                return (WithSign(flag, (((flag - 10) & 14) << 7) + data.Byte()), 0);
            }

            if (flag < 84)
            {
                var b0 = flag - 20;
                var b1 = data.Byte();
                return (WithSign(flag, 1 + (b0 & 0x30) + (b1 >> 4)), WithSign(flag >> 1, 1 + ((b0 & 0x0C) << 2) + (b1 & 0x0F)));
            }

            if (flag < 120)
            {
                var b0 = flag - 84;
                var dx = WithSign(flag, 1 + ((b0 / 12) << 8) + data.Byte());
                var dy = WithSign(flag >> 1, 1 + (((b0 % 12) >> 2) << 8) + data.Byte());
                return (dx, dy);
            }

            if (flag < 124)
            {
                var b0 = data.Byte();
                var b1 = data.Byte();
                var b2 = data.Byte();
                return (WithSign(flag, (b0 << 4) + (b1 >> 4)), WithSign(flag >> 1, ((b1 & 0x0F) << 8) + b2));
            }

            var c0 = data.Byte();
            var c1 = data.Byte();
            var c2 = data.Byte();
            var c3 = data.Byte();
            return (WithSign(flag, (c0 << 8) + c1), WithSign(flag >> 1, (c2 << 8) + c3));
        }

        private static void WriteInt16(MemoryStream output, short value)
        {
            Span<byte> bytes = stackalloc byte[2];
            BinaryPrimitives.WriteInt16BigEndian(bytes, value);
            output.Write(bytes);
        }

        /// <summary>One of the transformed table's streams, read from the start.</summary>
        private sealed class Reader(byte[] data, int start, int length)
        {
            private int _position = start;

            public int End { get; } = checked(start + length);

            public byte Byte()
            {
                if (_position >= End)
                {
                    throw new InvalidDataException("A WOFF2 glyph stream ends early.");
                }

                return data[_position++];
            }

            public ushort UInt16() => (ushort)((Byte() << 8) | Byte());

            public ReadOnlySpan<byte> Bytes(int count)
            {
                if (count < 0 || _position + count > End)
                {
                    throw new InvalidDataException("A WOFF2 glyph stream ends early.");
                }

                var span = data.AsSpan(_position, count);
                _position += count;
                return span;
            }

            // 255UInt16 (WOFF2 6.1.1).
            public int UInt255()
            {
                var code = Byte();
                return code switch
                {
                    253 => UInt16(),
                    255 => Byte() + 253,
                    254 => Byte() + 506,
                    _ => code,
                };
            }
        }
    }
}
