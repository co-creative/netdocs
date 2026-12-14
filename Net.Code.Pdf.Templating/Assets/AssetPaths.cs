namespace Net.Code.Pdf.Templating.Assets;

/// <summary>Full-path containment checks for the asset providers that read files.</summary>
internal static class AssetPaths
{
    /// <summary>Case-insensitive where the usual file systems are (Windows, macOS).</summary>
    public static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    /// <summary>
    /// Whether the full path <paramref name="fullPath"/> is <paramref name="root"/> or below it, both as written and
    /// with their symbolic links followed (so a link inside the root can't point outside it).
    /// </summary>
    public static bool IsInside(string root, string fullPath)
    {
        return IsInsideLexically(root, fullPath) && IsInsideLexically(ResolveLinks(root), ResolveLinks(fullPath));
    }

    /// <summary>Whether <paramref name="fullPath"/> is <paramref name="root"/> or below it, comparing the text.</summary>
    public static bool IsInsideLexically(string root, string fullPath)
    {
        var trimmedRoot = Path.TrimEndingDirectorySeparator(root);
        var trimmedPath = Path.TrimEndingDirectorySeparator(fullPath);
        if (trimmedPath.Equals(trimmedRoot, Comparison))
        {
            return true;
        }

        var prefix = trimmedRoot.EndsWith(Path.DirectorySeparatorChar) ? trimmedRoot : trimmedRoot + Path.DirectorySeparatorChar;
        return trimmedPath.StartsWith(prefix, Comparison);
    }

    /// <summary>
    /// <paramref name="fullPath"/> with every existing symbolic link (or junction) along it replaced by its final
    /// target, walking from the root of the path. Parts that don't exist are kept as written.
    /// </summary>
    public static string ResolveLinks(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root))
        {
            return fullPath;
        }

        var current = root;
        var parts = fullPath[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.Exists && info.LinkTarget is not null &&
                    info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
                {
                    current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target.FullName));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Can't be followed: compare the path as written.
            }
        }

        return current;
    }
}
