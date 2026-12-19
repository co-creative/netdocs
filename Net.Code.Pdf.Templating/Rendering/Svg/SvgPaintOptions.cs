namespace Net.Code.Pdf.Templating.Rendering.Svg;

/// <summary>
/// How <see cref="SvgPainter"/> writes pages beyond the self-contained snapshot form. The defaults give the snapshot
/// form, byte for byte: the playground's live preview turns both options on.
/// </summary>
internal sealed record SvgPaintOptions
{
    /// <summary>Self-contained pages without source attributes (the snapshot form).</summary>
    public static SvgPaintOptions Default { get; } = new();

    /// <summary>
    /// Writes <c>data-line</c> (the template line) and <c>data-segments</c> (a JSON array of
    /// <c>[offset, length, "data path"]</c> for the parts bound from placeholders) on every <c>&lt;text&gt;</c>.
    /// </summary>
    public bool SourceAttributes { get; init; }

    /// <summary>
    /// Writes the <c>@font-face</c> rules once for all pages (<see cref="SvgDocument.FontFaces"/>) with a family named
    /// after the font (<c>np-</c> and a hash of its name), instead of in every page; the pages then reference faces
    /// they don't contain.
    /// </summary>
    public bool SharedFonts { get; init; }

    /// <summary>
    /// Keeps the <c>@font-face</c> rule of each face between renders, so a render whose face uses the same characters
    /// as the last one doesn't subset and encode the font again. Only used with <see cref="SharedFonts"/>.
    /// </summary>
    public SvgFontFaceCache? FontCache { get; init; }
}

/// <summary>The pages of a document as SVG, with the shared <c>@font-face</c> rules when they were asked for.</summary>
/// <param name="Pages">One SVG document per page, in page order.</param>
/// <param name="FontFaces">
/// The <c>@font-face</c> rules of every declared face the pages use (CSS, one rule per line), with
/// <see cref="SvgPaintOptions.SharedFonts"/>; empty otherwise (each page has its own).
/// </param>
/// <param name="UsesStandardFonts">Whether a standard font wrote text: its glyphs are a browser's substitute.</param>
internal sealed record SvgDocument(IReadOnlyList<string> Pages, string FontFaces, bool UsesStandardFonts);

/// <summary>The last <c>@font-face</c> rule of each family, keyed by the font's size and the characters it covers.</summary>
internal sealed class SvgFontFaceCache
{
    private readonly Dictionary<string, (string Key, string Rule)> _rules = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    public string GetOrAdd(string family, int fontLength, IEnumerable<int> codePoints, Func<string> create)
    {
        ArgumentNullException.ThrowIfNull(codePoints);
        ArgumentNullException.ThrowIfNull(create);

        var key = fontLength.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + string.Join(',', codePoints);
        lock (_lock)
        {
            if (_rules.TryGetValue(family, out var cached) && cached.Key == key)
            {
                return cached.Rule;
            }
        }

        var rule = create();
        lock (_lock)
        {
            _rules[family] = (key, rule);
        }

        return rule;
    }
}

/// <summary>A record's live preview from one layout: its SVG pages, layout report and check results.</summary>
/// <param name="Svg">The pages, and the shared font faces when they were asked for.</param>
/// <param name="Report">The layout report of the same layout (pages, blocks, events).</param>
/// <param name="Checks">The results of the template's checks on that layout; <see langword="null"/> without checks.</param>
internal sealed record SvgPreview(SvgDocument Svg, Abstractions.LayoutReport Report, Abstractions.CheckReport? Checks);
