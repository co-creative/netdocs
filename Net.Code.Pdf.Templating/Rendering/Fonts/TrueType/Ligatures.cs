namespace Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

/// <summary>
/// The standard ligatures of a font: the <c>liga</c> feature of its <c>GSUB</c> table (ligature substitutions, also through
/// extension lookups) for Latin text, and only between Latin letters. A damaged table gives no ligatures instead of an
/// error: the text is still right without them. Immutable, so safe to share between threads.
/// </summary>
internal sealed class Ligatures
{
    private const int LigatureSubstitution = 4;
    private const int Extension = 7;

    // Real fonts have a few hundred at most; more is a damaged or hostile table.
    private const int MaximumLigatures = 10_000;
    private const int MaximumComponents = 16;

    public Ligatures(ReadOnlyMemory<byte> gsub, int glyphCount)
    {
        Lookups = Read(gsub, glyphCount);
    }

    /// <summary>For each lookup, in the order they apply: the ligatures by their first glyph, the preferred one first.</summary>
    public IReadOnlyList<IReadOnlyDictionary<ushort, IReadOnlyList<Ligature>>> Lookups { get; }

    /// <summary>Whether a character takes part in ligatures.</summary>
    public static bool IsLatinLetter(int codePoint) => codePoint
        is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z')
        or (>= 0x00C0 and <= 0x024F and not 0x00D7 and not 0x00F7)
        or (>= 0x1E00 and <= 0x1EFF);

    /// <summary>Replaces the glyphs of <paramref name="text"/>, one per character, by the ligatures the font has for them.</summary>
    public void Apply(ReadOnlySpan<char> text, List<ShapedGlyph> glyphs, Func<ushort, double> advance)
    {
        foreach (var lookup in Lookups)
        {
            for (var i = 0; i < glyphs.Count - 1; i++)
            {
                if (lookup.TryGetValue(glyphs[i].Id, out var candidates) && IsLatinLetter(text[glyphs[i].Start]) &&
                    Match(candidates, text, glyphs, i) is { } ligature)
                {
                    var last = glyphs[i + ligature.Rest.Count];
                    var first = glyphs[i];
                    glyphs.RemoveRange(i + 1, ligature.Rest.Count);
                    glyphs[i] = new ShapedGlyph(ligature.Glyph, first.Start, last.Start + last.Length - first.Start, advance(ligature.Glyph), 0);
                }
            }
        }
    }

    private static Ligature? Match(IReadOnlyList<Ligature> candidates, ReadOnlySpan<char> text, List<ShapedGlyph> glyphs, int first)
    {
        foreach (var candidate in candidates)
        {
            var matches = first + candidate.Rest.Count < glyphs.Count;
            for (var i = 0; matches && i < candidate.Rest.Count; i++)
            {
                var glyph = glyphs[first + 1 + i];
                matches = glyph.Id == candidate.Rest[i] && IsLatinLetter(text[glyph.Start]);
            }

            if (matches)
            {
                return candidate;
            }
        }

        return null;
    }

    private static List<IReadOnlyDictionary<ushort, IReadOnlyList<Ligature>>> Read(ReadOnlyMemory<byte> table, int glyphCount)
    {
        var result = new List<IReadOnlyDictionary<ushort, IReadOnlyList<Ligature>>>();
        try
        {
            var gsub = new FontData(table.Span, "GSUB");
            var total = 0;
            foreach (var subtables in OpenTypeLayout.Lookups(table, "GSUB", "latn", "liga", LigatureSubstitution, Extension))
            {
                var lookup = new Dictionary<ushort, List<Ligature>>();
                foreach (var subtable in subtables)
                {
                    int sets = gsub.UInt16(subtable + 4);
                    var index = 0;
                    foreach (var first in OpenTypeLayout.Covered(gsub, subtable + gsub.UInt16(subtable + 2), sets))
                    {
                        var set = subtable + gsub.UInt16(subtable + 6 + (index++ * 2L));
                        int count = gsub.UInt16(set);
                        if ((total += count) > MaximumLigatures)
                        {
                            return [];
                        }

                        for (var i = 0; i < count; i++)
                        {
                            var ligature = set + gsub.UInt16(set + 2 + (i * 2L));
                            var glyph = gsub.UInt16(ligature);
                            int components = gsub.UInt16(ligature + 2);
                            if (components is < 2 or > MaximumComponents || glyph == 0 || glyph >= glyphCount)
                            {
                                continue;
                            }

                            var rest = new ushort[components - 1];
                            for (var j = 0; j < rest.Length; j++)
                            {
                                rest[j] = gsub.UInt16(ligature + 4 + (j * 2L));
                            }

                            if (!lookup.TryGetValue(first, out var ligatures))
                            {
                                lookup[first] = ligatures = [];
                            }

                            ligatures.Add(new Ligature(glyph, rest));
                        }
                    }
                }

                result.Add(lookup.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<Ligature>)pair.Value));
            }

            return result;
        }
        catch (InvalidDataException)
        {
            return [];
        }
    }
}

/// <summary>A glyph that replaces a first glyph and the glyphs after it, <paramref name="Rest"/>.</summary>
internal sealed record Ligature(ushort Glyph, IReadOnlyList<ushort> Rest);
