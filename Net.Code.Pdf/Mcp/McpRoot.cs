using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.Mcp;

/// <summary>
/// The folder the MCP server may touch (<c>--root</c>, the current directory by default). Every path a tool gets is
/// resolved against it and refused when it lies outside, as written (<c>..</c>) or with its symbolic links and
/// junctions followed.
/// </summary>
internal sealed class McpRoot
{
    public McpRoot(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"The root '{fullPath}' (--root) is not an existing directory.");
        }

        FullPath = fullPath;
    }

    /// <summary>The root as a full path, without a trailing separator.</summary>
    public string FullPath { get; }

    /// <summary>Whether the full path <paramref name="fullPath"/> is the root or below it, links followed.</summary>
    public bool Contains(string fullPath) => AssetPaths.IsInside(FullPath, fullPath);

    /// <summary>
    /// The full path of <paramref name="path"/> (relative to the root, or absolute), or an
    /// <see cref="McpPathException"/> naming <paramref name="argument"/> when it is outside the root.
    /// </summary>
    public string Resolve(string path, string argument)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException($"The path '{argument}' is empty.", argument);
        }

        var fullPath = Path.GetFullPath(path, FullPath);
        if (!Contains(fullPath))
        {
            throw new McpPathException($"The path '{path}' ({argument}) is outside the root '{FullPath}'; nothing was read or written. Give a path below the root, relative to it.");
        }

        return fullPath;
    }
}

/// <summary>A path outside the server's root.</summary>
internal sealed class McpPathException(string message) : UnauthorizedAccessException(message);
