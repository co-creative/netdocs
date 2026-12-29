using System.Collections.Concurrent;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;

namespace Net.Code.Pdf.Templating;

/// <summary>
/// Reads the fonts and images of a template through its <see cref="IAssetProvider"/>: <c>data:</c> URI images are
/// decoded without the provider, and fonts read when the template was parsed are served from memory, parsed once for every
/// render. Safe to share between threads, as the provider is.
/// </summary>
internal sealed class AssetLoader
{
    private readonly IAssetProvider _provider;
    private readonly IReadOnlyDictionary<string, byte[]> _fonts;
    private readonly ConcurrentDictionary<string, TrueTypeFile> _parsedFonts = new(StringComparer.Ordinal);

    public AssetLoader(IAssetProvider provider, IReadOnlyDictionary<string, byte[]>? fonts = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _fonts = fonts ?? new Dictionary<string, byte[]>();
    }

    public IAssetProvider Provider => _provider;

    /// <summary>
    /// A font file, parsed the first time it is used. Only a font read with the template is kept: the provider could give
    /// another file the next time.
    /// </summary>
    public TrueTypeFile ReadFont(string path, string label, string displayName)
    {
        if (!_fonts.TryGetValue(path, out var bytes))
        {
            return TrueTypeFontMetrics.Parse(ReadAll(path, label), displayName);
        }

        return _parsedFonts.TryGetValue(path, out var font) ? font : _parsedFonts.GetOrAdd(path, TrueTypeFontMetrics.Parse(bytes, displayName));
    }

    /// <summary>
    /// Reads an image: a <c>data:</c> URI, or a file from the provider. A path that comes from record data
    /// (<paramref name="fromData"/>) must stay inside the asset root of a provider that reads files.
    /// </summary>
    /// <exception cref="InvalidOperationException">A path from data resolves outside the asset root.</exception>
    public byte[] ReadImage(string path, string label, bool fromData = false)
    {
        if (DataUri.IsDataUri(path))
        {
            return DataUri.Decode(path, label);
        }

        if (fromData)
        {
            CheckDataPath(path, label);
        }

        return ReadAll(path, label);
    }

    /// <summary>Checks that a path from record data stays inside the asset root of a provider that reads files.</summary>
    /// <exception cref="InvalidOperationException">It resolves outside the asset root.</exception>
    public void CheckDataPath(string path, string label)
    {
        if (!DataUri.IsDataUri(path) && !string.IsNullOrWhiteSpace(path) &&
            _provider is IConfinedAssetProvider confined && !confined.IsInsideAssetRoot(path))
        {
            throw new InvalidOperationException(
                $"{label} '{path}' comes from the record and resolves outside the asset root " +
                $"{confined.DescribeAssetRoot()}; a path from data must name a file inside it.");
        }
    }

    public byte[] ReadAll(string path, string label)
    {
        using var stream = Open(path, label);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>A path for messages: <c>data:</c> URIs are cut short.</summary>
    public static string Describe(string path)
    {
        const int MaxLength = 48;
        return DataUri.IsDataUri(path) && path.Length > MaxLength ? path[..MaxLength] + "..." : path;
    }

    private Stream Open(string path, string label)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new FileNotFoundException($"{label} is required.");
        }

        if (!_provider.TryOpen(path, out var stream))
        {
            throw new FileNotFoundException($"{label} '{Describe(path)}' was not found in {_provider}.", path);
        }

        return stream;
    }
}
