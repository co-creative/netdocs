namespace Net.Code.Pdf.Templating.IO;

internal static class AssetPathResolver
{
    public static string ResolveFilePath(string rawPath, string? baseDirectory, string label)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            throw new ArgumentException($"{label} is required.", nameof(rawPath));
        }

        var fullPath = Path.IsPathRooted(rawPath)
            ? Path.GetFullPath(rawPath)
            : Path.GetFullPath(Path.Combine(baseDirectory ?? Directory.GetCurrentDirectory(), rawPath));

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"{label} was not found: '{fullPath}'.", fullPath);
        }

        return fullPath;
    }
}
