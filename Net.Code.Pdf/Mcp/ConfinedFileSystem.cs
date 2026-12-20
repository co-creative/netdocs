using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.Mcp;

/// <summary>
/// The MCP server's file system: the real one, confined to <see cref="McpRoot"/>. Relative paths resolve against the
/// root, not the process's current directory. A path outside the root doesn't exist for the queries and throws an
/// <see cref="McpPathException"/> for every other operation, so a template can't read a font or image outside the
/// root either. Without <paramref name="allowWrite"/>, every operation that changes the disk throws.
/// </summary>
internal sealed class ConfinedFileSystem(McpRoot root, bool allowWrite) : ITemplateFileSystem
{
    private readonly TemplateFileSystem _inner = new();

    public bool AllowWrite { get; } = allowWrite;

    public string CurrentDirectory => root.FullPath;

    public string GetFullPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path, root.FullPath);
    }

    public string? GetDirectoryName(string path) => _inner.GetDirectoryName(path);

    public bool FileExists(string path)
    {
        var fullPath = GetFullPath(path);
        return root.Contains(fullPath) && _inner.FileExists(fullPath);
    }

    public bool DirectoryExists(string path)
    {
        var fullPath = GetFullPath(path);
        return root.Contains(fullPath) && _inner.DirectoryExists(fullPath);
    }

    public IEnumerable<string> EnumerateFiles(string path)
    {
        var fullPath = GetFullPath(path);
        return root.Contains(fullPath) ? _inner.EnumerateFiles(fullPath).Where(root.Contains) : [];
    }

    public void CreateDirectory(string path) => _inner.CreateDirectory(Writable(path));

    public Stream OpenRead(string path) => _inner.OpenRead(Inside(path));

    public Stream OpenWrite(string path) => _inner.OpenWrite(Writable(path));

    public void DeleteFile(string path) => _inner.DeleteFile(Writable(path));

    public void DeleteDirectory(string path) => _inner.DeleteDirectory(Writable(path));

    public void MoveFile(string sourcePath, string destinationPath, bool overwrite) =>
        _inner.MoveFile(Writable(sourcePath), Writable(destinationPath), overwrite);

    private string Inside(string path)
    {
        var fullPath = GetFullPath(path);
        return root.Contains(fullPath)
            ? fullPath
            : throw new McpPathException($"The path '{path}' is outside the root '{root.FullPath}'.");
    }

    private string Writable(string path)
    {
        var fullPath = Inside(path);
        return AllowWrite
            ? fullPath
            : throw new UnauthorizedAccessException(McpMessages.WritingDisabled);
    }
}

/// <summary>Messages more than one part of the server uses.</summary>
internal static class McpMessages
{
    public const string WritingDisabled =
        "Writing is disabled: the server runs read-only. Restart it with 'netpdf mcp --allow-write' to write files.";
}
