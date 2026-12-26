namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Names a template may still have from an earlier version, or that people guess, with the name that is right. Front
/// matter names are full paths (<c>page.marginsCm</c>), attributes are <c>:::directive name</c>.
/// </summary>
internal static class KnownNames
{
    /// <summary>The old name of <c>page.margins</c>, whose values had another order (top, left, bottom, right).</summary>
    public const string OldMargins = "marginsCm";

    private static readonly Dictionary<string, string> Renamed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["page.widthCm"] = "width",
        ["page.heightCm"] = "height",
        ["page." + OldMargins] = "margins",
        ["page.marginTopCm"] = "marginTop",
        ["page.marginBottomCm"] = "marginBottom",
        ["page.marginLeftCm"] = "marginLeft",
        ["page.marginRightCm"] = "marginRight",
        [":::paragraph leftCm"] = "left",
        [":::paragraph topCm"] = "top",
        [":::paragraph widthCm"] = "width",
        [":::paragraph heightCm"] = "height",
        [":::paragraph paddingCm"] = "padding",
        [":::image imagePath"] = "path",
        [":::image leftCm"] = "left",
        [":::image topCm"] = "top",
        [":::image widthCm"] = "width",
        [":::image heightCm"] = "height",
        [":::spacer spacingCm"] = "height",
        [":::spacer spacing"] = "height",
    };

    private static readonly Dictionary<string, string> Guesses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["title"] = "documentTitle",
        ["language"] = "culture",
        ["lang"] = "culture",
        ["page.margin"] = "margins",
        ["theme.font"] = "fontName",
        ["theme.fontFamily"] = "fontName",
        ["theme.hyphenation"] = "hyphenate",
        ["theme.footnotes"] = "page.footnotes",
        ["footnotes"] = "page.footnotes",
        [":::image src"] = "path",
        [":::spacer size"] = "height",
        [":::toc depth"] = "levels",
        [":::paragraph align"] = "alignment",
        [":::image align"] = "alignment",
        [":::paragraph font"] = "fontName",
    };

    /// <summary>The attribute's name as the dictionaries write it.</summary>
    public static string Attribute(string directive, string name) => $":::{directive} {name}";

    /// <summary>
    /// What to write instead of a name from before, as a sentence, or <see langword="null"/>; the diagnostic gets a fix.
    /// </summary>
    public static string? RenamedMessage(string path, string name)
    {
        if (!Renamed.TryGetValue(path, out var current))
        {
            return null;
        }

        NameSuggestion.Recorder.Current?.Add(new SuggestedName(name, [current]));
        return name.Equals(OldMargins, StringComparison.OrdinalIgnoreCase)
            ? "page.marginsCm is now page.margins, in the order [top, right, bottom, left] (it was top, left, bottom, right)."
            : path.StartsWith(':')
                ? $"{path[..path.IndexOf(' ', StringComparison.Ordinal)]} attribute '{name}' is now '{current}'."
                : $"{path} is now {path[..^name.Length]}{current}.";
    }

    /// <summary><c> Did you mean 'x'?</c>: the known guess, else the closest of <paramref name="candidates"/>, else empty.</summary>
    public static string DidYouMean(string path, string name, IReadOnlyCollection<string> candidates)
    {
        if (!Guesses.TryGetValue(path, out var guess))
        {
            return NameSuggestion.DidYouMean(name, candidates);
        }

        // A key of another section can't be fixed by replacing the name.
        if (!guess.Contains('.', StringComparison.Ordinal))
        {
            NameSuggestion.Recorder.Current?.Add(new SuggestedName(name, [guess]));
        }

        return $" Did you mean '{guess}'?";
    }
}
