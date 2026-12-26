using Net.Code.Pdf.Templating.Diagnostics;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// One block of a template body as it was read: its template line, nesting depth (0 at the top), kind
/// (<c>heading 2</c>, <c>paragraph</c>, <c>list</c>, <c>item</c>, <c>:::table</c>, ...), a detail (the heading text,
/// the list type and items, the table columns and rows source, ...) and the codes of its warnings.
/// </summary>
internal sealed record TemplateOutlineEntry(int Line, int Depth, string Kind, string Detail, IReadOnlyList<string> WarningCodes);

/// <summary>
/// What the body compiler noticed while reading a body: its warnings and its outline. Filled by one compile, then
/// only read.
/// </summary>
internal sealed class BodyDiagnostics
{
    private readonly List<Entry> _entries = [];
    private readonly List<(TemplateWarning Warning, Entry? Entry)> _warnings = [];
    private readonly List<TemplateWarning> _decorativeImages = [];

    /// <summary>
    /// The warnings, by line (in reading order within a line), read-only: a parsed template is shared between
    /// threads, so a caller can't change its list.
    /// </summary>
    public IReadOnlyList<TemplateWarning> Warnings() =>
        Array.AsReadOnly(_warnings.Select(item => item.Warning).OrderBy(warning => warning.Line).ToArray());

    /// <summary>The outline, in document order.</summary>
    public IReadOnlyList<TemplateOutlineEntry> Outline() =>
        _entries.Select(entry => new TemplateOutlineEntry(
                entry.Line,
                entry.Depth,
                entry.Kind,
                entry.Detail,
                _warnings.Where(item => item.Entry == entry).Select(item => item.Warning.Code).ToArray()))
            .ToArray();

    internal Entry Add(int line, int depth, string kind, string detail)
    {
        var entry = new Entry(line, depth, kind, detail);
        _entries.Add(entry);
        return entry;
    }

    /// <summary>
    /// The images without alternative text, each as a <see cref="TemplateWarningCodes.DecorativeImage"/> warning with
    /// its range; reported only under PDF/UA, so kept apart from <see cref="Warnings"/>.
    /// </summary>
    public IReadOnlyList<TemplateWarning> DecorativeImages() => Array.AsReadOnly(_decorativeImages.ToArray());

    internal void AddDecorativeImage(TemplateWarning warning) => _decorativeImages.Add(warning);

    /// <summary>Adds a warning about <paramref name="entry"/>'s block; without it, about the last block at or before its line.</summary>
    internal void Warn(Entry? entry, string code, int line, string message, WarningLocation? location = null)
    {
        entry ??= _entries.LastOrDefault(candidate => candidate.Line <= line);
        var warning = new TemplateWarning(code, line, message);
        _warnings.Add((location?.Apply(warning) ?? warning, entry));
    }

    internal sealed class Entry(int line, int depth, string kind, string detail)
    {
        public int Line { get; } = line;

        public int Depth { get; } = depth;

        public string Kind { get; } = kind;

        public string Detail { get; set; } = detail;
    }
}

/// <summary>The stable codes of <see cref="TemplateWarning"/>.</summary>
internal static class TemplateWarningCodes
{
    public const string SetextHeading = "SETEXT_HEADING";
    public const string OrderedListStart = "ORDERED_LIST_START";
    public const string IndentedCode = "INDENTED_CODE";
    public const string UndefinedReference = "UNDEFINED_REFERENCE";
    public const string CollapsedBlankLines = "COLLAPSED_BLANK_LINES";
    public const string BrandOverride = "BRAND_OVERRIDE";
    public const string HeadingAttributes = "HEADING_ATTRIBUTES";
    public const string FloatIgnored = "FLOAT_IGNORED";
    public const string DecorativeImage = "DECORATIVE_IMAGE";
}
