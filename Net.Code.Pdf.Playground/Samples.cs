using System.Text;

namespace Net.Code.Pdf.Playground;

/// <summary>A sample: a template and its JSON data, embedded from the repository's examples.</summary>
internal sealed record Sample(string Name, string Title, string Template, string Data);

/// <summary>The samples and assets embedded in the playground (see the project file).</summary>
internal static class Samples
{
    /// <summary>The sample shown when the address names none.</summary>
    public const string DefaultName = "quote";

    private static readonly (string Name, string Title)[] Catalogue =
    [
        ("quote", "Quote (quick start)"),
        ("invoice", "Invoice: Lato, logo, nl-BE"),
        ("typography", "Typography: headings and justified text"),
        ("letterhead", "Letterhead: an SVG logo with gradients"),
        ("markdown", "Markdown: lists, quotes, code, links"),
        ("helix", "Helix Labs: release notes, PDF/A and PDF/UA"),
        ("aurora", "Aurora Studio: a proposal with a cover"),
        ("maison", "Maison Verte: a menu in fr-BE"),
        ("booklet", "Slow Bread: a booklet with figures, columns and footnotes"),
        ("vandam", "Van Dam Advocaten: a letter, Times, nl-BE"),
    ];

    private static readonly Lazy<IReadOnlyList<Sample>> Loaded = new(() =>
        [.. Catalogue.Select(entry => new Sample(
            entry.Name,
            entry.Title,
            ReadText($"samples/{entry.Name}/template.md"),
            ReadText($"samples/{entry.Name}/data.json")))]);

    public static IReadOnlyList<Sample> All => Loaded.Value;

    public static Sample? Find(string? name) => All.FirstOrDefault(sample => sample.Name == name);

    /// <summary>The sample whose template and data are exactly this text, if any.</summary>
    public static Sample? Matching(string template, string data) =>
        All.FirstOrDefault(sample => sample.Template == template && sample.Data == data);

    /// <summary>The embedded images and brand files, by file name.</summary>
    public static IReadOnlyDictionary<string, byte[]> Assets { get; } = LoadAssets();

    /// <summary>The fonts the playground serves as files (<c>fonts/&lt;name&gt;</c>), fetched when a template uses one.</summary>
    public static IReadOnlyList<string> FontNames { get; } =
        [.. ReadText("fonts.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static Dictionary<string, byte[]> LoadAssets()
    {
        const string prefix = "assets/";
        var assembly = typeof(Samples).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToDictionary(name => name[prefix.Length..], ReadBytes, StringComparer.OrdinalIgnoreCase);
    }

    // Line endings as a textarea gives them, so an unchanged sample compares equal on every checkout.
    private static string ReadText(string resource) => Encoding.UTF8.GetString(ReadBytes(resource)).ReplaceLineEndings("\n");

    private static byte[] ReadBytes(string resource)
    {
        using var stream = typeof(Samples).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The playground has no embedded resource '{resource}'.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
