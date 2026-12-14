using System.Diagnostics.CodeAnalysis;
using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.Templating.IO;

/// <summary>
/// The CLI's assets: files through <see cref="ITemplateFileSystem"/>, relative to the template's directory. Paths
/// written in the template may use <c>..</c> and absolute paths (the person running the CLI owns these files, and the
/// shipped examples use <c>../assets</c>); image paths that come from record data must stay inside the asset root
/// (the template's directory, or <c>--assets</c>). Applications use the confined <see cref="DirectoryAssetProvider"/>.
/// </summary>
internal sealed class FileSystemAssetProvider : IAssetProvider, IConfinedAssetProvider
{
    private readonly ITemplateFileSystem _fileSystem;
    private readonly string _baseDirectory;
    private readonly string _assetRoot;

    /// <param name="fileSystem">The file system to read.</param>
    /// <param name="baseDirectory">Where relative paths start: the template's directory (default: the current one).</param>
    /// <param name="assetRoot">The directory data-driven paths must stay inside; defaults to <paramref name="baseDirectory"/>.</param>
    public FileSystemAssetProvider(ITemplateFileSystem fileSystem, string? baseDirectory, string? assetRoot = null)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _baseDirectory = baseDirectory ?? _fileSystem.CurrentDirectory;
        _assetRoot = _fileSystem.GetFullPath(assetRoot ?? _baseDirectory);
    }

    public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        if (!TryGetFullPath(path, out var fullPath) || !_fileSystem.FileExists(fullPath))
        {
            return false;
        }

        stream = _fileSystem.OpenRead(fullPath);
        return true;
    }

    public string DescribeAssetRoot() => $"'{_assetRoot}' (choose another root with --assets)";

    public bool IsInsideAssetRoot(string path)
    {
        return TryGetFullPath(path, out var fullPath) && AssetPaths.IsInside(_assetRoot, fullPath);
    }

    public override string ToString() => $"'{_baseDirectory}'";

    private bool TryGetFullPath(string path, [NotNullWhen(true)] out string? fullPath)
    {
        fullPath = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            fullPath = Path.IsPathRooted(path)
                ? _fileSystem.GetFullPath(path)
                : _fileSystem.GetFullPath(Path.Combine(_baseDirectory, path));
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
