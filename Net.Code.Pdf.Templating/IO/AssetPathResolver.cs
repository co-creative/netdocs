namespace Net.Code.Pdf.Templating.IO;

internal static class AssetPathResolver
{
    public static string ResolveFilePath(
        string rawPath,
        string? baseDirectory,
        string label,
        ITemplateFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);

        if (string.IsNullOrWhiteSpace(rawPath))
        {
            throw new ArgumentException($"{label} is required.", nameof(rawPath));
        }

        var fullPath = Path.IsPathRooted(rawPath)
            ? fileSystem.GetFullPath(rawPath)
            : fileSystem.GetFullPath(Path.Combine(baseDirectory ?? fileSystem.CurrentDirectory, rawPath));

        if (!fileSystem.FileExists(fullPath))
        {
            throw new FileNotFoundException($"{label} was not found: '{fullPath}'.", fullPath);
        }

        return fullPath;
    }
}
