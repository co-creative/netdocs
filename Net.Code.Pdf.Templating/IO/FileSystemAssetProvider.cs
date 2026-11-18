using System.Diagnostics.CodeAnalysis;
using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.Templating.IO;

/// <summary>
/// The CLI's assets: files through <see cref="ITemplateFileSystem"/>, relative to the template's directory, with
/// <c>..</c> and absolute paths allowed (the person running the CLI owns these files, and the shipped examples use
/// <c>../assets</c>). Applications use the confined <see cref="DirectoryAssetProvider"/> instead.
/// </summary>
internal sealed class FileSystemAssetProvider : IAssetProvider
{
    private readonly ITemplateFileSystem _fileSystem;
    private readonly string? _baseDirectory;

    public FileSystemAssetProvider(ITemplateFileSystem fileSystem, string? baseDirectory)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _baseDirectory = baseDirectory;
    }

    public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.IsPathRooted(path)
                ? _fileSystem.GetFullPath(path)
                : _fileSystem.GetFullPath(Path.Combine(_baseDirectory ?? _fileSystem.CurrentDirectory, path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (!_fileSystem.FileExists(fullPath))
        {
            return false;
        }

        stream = _fileSystem.OpenRead(fullPath);
        return true;
    }

    public override string ToString() => $"'{_baseDirectory ?? _fileSystem.CurrentDirectory}'";
}
