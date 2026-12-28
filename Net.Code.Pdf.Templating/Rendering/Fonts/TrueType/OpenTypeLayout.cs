using System.Text;

namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>What the layout tables <c>GPOS</c> and <c>GSUB</c> have in common: scripts, features, lookups and coverage.</summary>
internal static class OpenTypeLayout
{
    /// <summary>
    /// The offsets of a feature's subtables of one type, by lookup in the order they apply, for a script, else for the
    /// default script, else for Latin (as HarfBuzz chooses). None when the table is damaged.
    /// </summary>
    public static long[][] Lookups(ReadOnlyMemory<byte> table, string name, string script, string feature, int type, int extension)
    {
        if (table.IsEmpty)
        {
            return [];
        }

        try
        {
            var data = new FontData(table.Span, name);
            Span<byte> tag = stackalloc byte[4];
            Encoding.ASCII.GetBytes(feature, tag);
            long scripts = data.UInt16(4);
            var language = LanguageSystem(data, scripts, script) ?? LanguageSystem(data, scripts, "DFLT") ?? LanguageSystem(data, scripts, "latn");
            if (language is not { } system)
            {
                return [];
            }

            long features = data.UInt16(6);
            var indexes = new SortedSet<int>();
            int featureCount = data.UInt16(system + 4);
            for (var i = 0; i < featureCount; i++)
            {
                var record = features + 2 + (data.UInt16(system + 6 + (i * 2L)) * 6L);
                if (!data.Slice(record, 4).SequenceEqual(tag))
                {
                    continue;
                }

                var offset = features + data.UInt16(record + 4);
                int count = data.UInt16(offset + 2);
                for (var j = 0; j < count; j++)
                {
                    indexes.Add(data.UInt16(offset + 4 + (j * 2L)));
                }
            }

            var result = new List<long[]>();
            foreach (var index in indexes)
            {
                if (Subtables(data, index, type, extension) is { Length: > 0 } subtables)
                {
                    result.Add(subtables);
                }
            }

            return [.. result];
        }
        catch (InvalidDataException)
        {
            return [];
        }
    }

    // The default language system of a script; null when the font doesn't have the script (or no default for it).
    private static long? LanguageSystem(FontData data, long scripts, string tag)
    {
        Span<byte> name = stackalloc byte[4];
        Encoding.ASCII.GetBytes(tag, name);
        int count = data.UInt16(scripts);
        for (var i = 0; i < count; i++)
        {
            var record = scripts + 2 + (i * 6L);
            if (data.Slice(record, 4).SequenceEqual(name))
            {
                var script = scripts + data.UInt16(record + 4);
                var offset = data.UInt16(script);
                return offset == 0 ? null : script + offset;
            }
        }

        return null;
    }

    private static long[] Subtables(FontData data, int index, int wanted, int extension)
    {
        long lookups = data.UInt16(8);
        if (index >= data.UInt16(lookups))
        {
            return [];
        }

        var lookup = lookups + data.UInt16(lookups + 2 + (index * 2L));
        int type = data.UInt16(lookup);
        int count = data.UInt16(lookup + 4);
        var result = new List<long>(count);
        for (var i = 0; i < count; i++)
        {
            var subtable = lookup + data.UInt16(lookup + 6 + (i * 2L));
            int subtableType = type;
            if (type == extension)
            {
                subtableType = data.UInt16(subtable + 2);
                subtable += data.UInt32(subtable + 4);
            }

            if (subtableType == wanted)
            {
                result.Add(subtable);
            }
        }

        return [.. result];
    }

    /// <summary>The index of a glyph in a coverage table, or -1.</summary>
    public static int CoverageIndex(FontData data, long coverage, ushort glyph)
    {
        var ranges = data.UInt16(coverage) == 2;
        var size = ranges ? 6 : 2;
        int low = 0, high = data.UInt16(coverage + 2) - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var record = coverage + 4 + (middle * (long)size);
            int start = data.UInt16(record);
            int end = ranges ? data.UInt16(record + 2) : start;
            if (glyph < start)
            {
                high = middle - 1;
            }
            else if (glyph > end)
            {
                low = middle + 1;
            }
            else
            {
                return ranges ? data.UInt16(record + 4) + glyph - start : middle;
            }
        }

        return -1;
    }

    /// <summary>The first <paramref name="maximum"/> glyphs of a coverage table, in the order of their index.</summary>
    public static List<ushort> Covered(FontData data, long coverage, int maximum)
    {
        var result = new List<ushort>();
        var ranges = data.UInt16(coverage) == 2;
        int count = data.UInt16(coverage + 2);
        for (var i = 0; i < count && result.Count < maximum; i++)
        {
            var record = coverage + 4 + (i * (ranges ? 6L : 2L));
            int start = data.UInt16(record);
            int end = ranges ? data.UInt16(record + 2) : start;
            for (var glyph = start; glyph <= end && result.Count < maximum; glyph++)
            {
                result.Add((ushort)glyph);
            }
        }

        return result;
    }
}
