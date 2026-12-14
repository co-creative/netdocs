using System.Diagnostics.CodeAnalysis;

namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// Reads assets from a directory. Relative paths resolve against <see cref="BaseDirectory"/> (by default the root
/// itself) and every path, relative or absolute, must stay inside <see cref="RootDirectory"/>: a template can't
/// read files outside it, whatever its paths or its data say.
/// </summary>
public sealed class DirectoryAssetProvider : IAssetProvider, IConfinedAssetProvider
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private readonly string _rootWithSeparator;

    /// <param name="rootDirectory">The directory assets are read from; nothing outside it is readable.</param>
    /// <param name="baseDirectory">
    /// The directory relative paths start from, inside <paramref name="rootDirectory"/>; defaults to the root. For a
    /// layout with <c>templates/</c> and <c>assets/</c> side by side, use the parent as root and <c>templates/</c>
    /// as base, so <c>../assets/logo.png</c> works.
    /// </param>
    public DirectoryAssetProvider(string rootDirectory, string? baseDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        RootDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));
        _rootWithSeparator = RootDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? RootDirectory
            : RootDirectory + Path.DirectorySeparatorChar;
        BaseDirectory = baseDirectory is null
            ? RootDirectory
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory, RootDirectory));

        if (!IsInsideRoot(BaseDirectory))
        {
            throw new ArgumentException(
                $"The base directory '{BaseDirectory}' is not inside the root directory '{RootDirectory}'.",
                nameof(baseDirectory));
        }
    }

    /// <summary>The directory nothing outside of is read.</summary>
    public string RootDirectory { get; }

    /// <summary>The directory relative paths resolve against.</summary>
    public string BaseDirectory { get; }

    public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        if (!TryResolve(path, out var fullPath) || !File.Exists(fullPath))
        {
            return false;
        }

        stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return true;
    }

    /// <summary>The full path of <paramref name="path"/>, when it stays inside the root directory.</summary>
    public bool TryResolve(string path, [NotNullWhen(true)] out string? fullPath)
    {
        fullPath = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string candidate;
        try
        {
            candidate = Path.GetFullPath(path, BaseDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (!IsInsideRoot(candidate))
        {
            return false;
        }

        fullPath = candidate;
        return true;
    }

    public override string ToString() => $"directory '{RootDirectory}'";

    string IConfinedAssetProvider.DescribeAssetRoot() => $"'{RootDirectory}'";

    bool IConfinedAssetProvider.IsInsideAssetRoot(string path)
    {
        return TryResolve(path, out var fullPath) && AssetPaths.IsInside(RootDirectory, fullPath);
    }

    private bool IsInsideRoot(string fullPath)
    {
        return fullPath.Equals(RootDirectory, PathComparison) ||
            fullPath.StartsWith(_rootWithSeparator, PathComparison);
    }
}
