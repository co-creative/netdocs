using Net.Code.Pdf.Playground;

namespace Net.Code.Pdf.UnitTests;

/// <summary>The playground's assets with its fonts read from <c>example/fonts</c>, as the browser fetches them.</summary>
internal static class PlaygroundTestAssets
{
    /// <summary>The font files by name, from every folder under <c>example/fonts</c>.</summary>
    private static readonly Lazy<IReadOnlyDictionary<string, string>> FontFiles = new(() =>
        Directory.EnumerateFiles(TemplateRenderingIntegrationTests.ExamplePath("fonts"), "*.ttf", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase));

    /// <summary>Every embedded asset and every served font, all loaded: renders without fetching.</summary>
    public static PlaygroundAssets All { get; } = new(
        new Dictionary<string, byte[]>(
            Samples.Assets.Concat(Samples.FontNames.Select(name => KeyValuePair.Create(name, File.ReadAllBytes(FontFiles.Value[name])))),
            StringComparer.OrdinalIgnoreCase),
        Samples.FontNames,
        (name, _) => throw new InvalidOperationException($"'{name}' is loaded already; nothing is fetched."));

    /// <summary>The playground's assets with no font fetched yet; <paramref name="fetched"/> records each fetch.</summary>
    public static PlaygroundAssets Fetching(List<string> fetched) => new(
        Samples.Assets,
        Samples.FontNames,
        (name, _) =>
        {
            fetched.Add(name);
            return FontFiles.Value.TryGetValue(name, out var path)
                ? Task.FromResult(File.ReadAllBytes(path))
                : Task.FromException<byte[]>(new HttpRequestException($"404 fonts/{name}"));
        });
}
