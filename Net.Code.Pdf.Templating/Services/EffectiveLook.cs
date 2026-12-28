using System.Globalization;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Every look key in effect for a template (<c>template explain --effective</c>): its value and where it comes from,
/// the template, its brand file or the default.
/// </summary>
internal static class EffectiveLook
{
    /// <summary>The look keys in their fixed order, each with its default as text.</summary>
    private static readonly (string Key, string Default)[] Keys =
    [
        ("culture", "invariant"),
        ("page.size", "A4"),
        ("page.width", "(page.size)"),
        ("page.height", "(page.size)"),
        ("page.marginTop", Number(LayoutEngine.DefaultMarginCm)),
        ("page.marginBottom", Number(LayoutEngine.DefaultMarginCm)),
        ("page.marginLeft", Number(LayoutEngine.DefaultMarginCm)),
        ("page.marginRight", Number(LayoutEngine.DefaultMarginCm)),
        ("page.facingPages", "false"),
        ("page.footnotes", "end"),
        ("theme.fontName", FontRegistry.DefaultFontName),
        ("theme.codeFontName", FontRegistry.DefaultCodeFontName),
        ("theme.fontSize", Number(LayoutEngine.DefaultFontSize)),
        ("theme.textColor", Hex(RgbColor.Black)),
        ("theme.accentColor", Hex(RgbColor.DefaultAccent)),
        ("theme.headerText", "(none)"),
        ("theme.footerText", "(none)"),
        ("theme.firstPageHeaderText", "(theme.headerText)"),
        ("theme.firstPageFooterText", "(theme.footerText)"),
        ("theme.pageNumberText", LayoutEngine.DefaultPageNumberText),
        ("theme.lineHeight", "(the font's)"),
        ("theme.fallbackFonts", "(none)"),
        ("theme.hyphenate", "false"),
        ("theme.evenSpacing", "false"),
        ("theme.ligatures", "false"),
        ("theme.kernStandardFonts", "false"),
    ];

    /// <summary>
    /// The look keys of <paramref name="definition"/> in a fixed order, then its declared fonts: each value set by the
    /// template or its brand, or else the default.
    /// </summary>
    public static IReadOnlyList<LookValue> Of(MarkdownTemplateDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var set = definition.Look.ToDictionary(value => value.Key, StringComparer.OrdinalIgnoreCase);
        var values = Keys
            .Select(key => set.TryGetValue(key.Key, out var value) ? value : new LookValue(key.Key, key.Default, LookSource.Default, 0))
            .ToList();
        values.AddRange(definition.Look.Where(value => value.Key.StartsWith("styles.", StringComparison.Ordinal)));
        values.AddRange(definition.Look.Where(value => value.Key.StartsWith("fonts.", StringComparison.Ordinal)));
        // With facing pages the margins at the sides are the inner and the outer one.
        return definition.Page?.FacingPages != true ? values : [.. values.Select(value => value.Key switch
        {
            "page.marginLeft" => value with { Key = "page.marginInner" },
            "page.marginRight" => value with { Key = "page.marginOuter" },
            _ => value,
        })];
    }

    /// <summary>A value's source as <c>template explain --effective</c> prints it: <c>template</c>, <c>brand path</c> or <c>default</c>.</summary>
    public static string Describe(LookValue value, TemplateBrand? brand) => value.Source switch
    {
        LookSource.Template => "template",
        LookSource.Brand => $"brand {brand?.Path}",
        _ => "default",
    };

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Hex(RgbColor color) =>
        string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
}
