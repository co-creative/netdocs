using System.Diagnostics.CodeAnalysis;
using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.Playground;

/// <summary>
/// Resolves an asset path by its file name only, so a template can keep the relative paths it uses in the repository
/// (<c>../fonts/Lato-Regular.ttf</c>) or simply name the file (<c>Lato-Regular.ttf</c>).
/// </summary>
internal sealed class FileNameAssetProvider(IReadOnlyDictionary<string, byte[]> assets) : IAssetProvider
{
    public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        var name = path.Replace('\\', '/').Split('/')[^1];
        if (!assets.TryGetValue(name, out var bytes))
        {
            return false;
        }

        stream = new MemoryStream(bytes, writable: false);
        return true;
    }

    public override string ToString() => "the playground's assets";
}
