namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// Reads the fonts and images of a template through its <see cref="IAssetProvider"/>: <c>data:</c> URI images are
/// decoded without the provider, and fonts read when the template was parsed are served from memory.
/// </summary>
internal sealed class AssetLoader
{
    private readonly IAssetProvider _provider;
    private readonly IReadOnlyDictionary<string, byte[]> _fonts;

    public AssetLoader(IAssetProvider provider, IReadOnlyDictionary<string, byte[]>? fonts = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _fonts = fonts ?? new Dictionary<string, byte[]>();
    }

    public IAssetProvider Provider => _provider;

    public byte[] ReadFont(string path, string label)
    {
        return _fonts.TryGetValue(path, out var bytes) ? bytes : ReadAll(path, label);
    }

    public byte[] ReadImage(string path, string label)
    {
        return DataUri.IsDataUri(path) ? DataUri.Decode(path, label) : ReadAll(path, label);
    }

    /// <summary>The first <paramref name="length"/> bytes of an image (fewer when it is shorter).</summary>
    public byte[] ReadImageHeader(string path, string label, int length)
    {
        if (DataUri.IsDataUri(path))
        {
            var bytes = DataUri.Decode(path, label);
            return bytes.Length <= length ? bytes : bytes[..length];
        }

        using var stream = Open(path, label);
        var buffer = new byte[length];
        var read = stream.ReadAtLeast(buffer, length, throwOnEndOfStream: false);
        return buffer[..read];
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
