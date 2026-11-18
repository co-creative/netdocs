using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// Assets held in memory by name, for images and fonts that don't live on disk (generated, downloaded, cached).
/// Names match the paths in the template case-insensitively, with <c>/</c> and <c>\</c> treated alike and a leading
/// <c>./</c> ignored. The byte arrays are not copied: don't change them while the provider is in use.
/// </summary>
public sealed class InMemoryAssetProvider : IAssetProvider
{
    private readonly FrozenDictionary<string, byte[]> _assets;

    public InMemoryAssetProvider(IEnumerable<KeyValuePair<string, byte[]>> assets)
    {
        ArgumentNullException.ThrowIfNull(assets);

        var normalized = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, bytes) in assets)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(bytes);

            if (!normalized.TryAdd(Normalize(name), bytes))
            {
                throw new ArgumentException($"The asset '{name}' is given more than once.", nameof(assets));
            }
        }

        _assets = normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A provider without assets: only <c>data:</c> URI images work.</summary>
    public static InMemoryAssetProvider Empty { get; } = new([]);

    /// <summary>The asset names, normalised.</summary>
    public IReadOnlyCollection<string> Names => _assets.Keys;

    public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        if (string.IsNullOrWhiteSpace(path) || !_assets.TryGetValue(Normalize(path), out var bytes))
        {
            return false;
        }

        stream = new MemoryStream(bytes, writable: false);
        return true;
    }

    public override string ToString() => _assets.Count == 0 ? "no assets" : "in-memory assets";

    private static string Normalize(string path)
    {
        var normalized = path.Trim().Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized;
    }
}
