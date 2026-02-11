namespace Net.Code.Pdf.IO;

public static class OutputNameBuilder
{
    public static IReadOnlyList<string> BuildSplitOutputPaths(
        string inputPath,
        string? outputPath,
        IReadOnlyList<string>? suffixes,
        int outputCount)
    {
        if (outputCount <= 0)
        {
            throw new ArgumentException("Output count must be greater than zero.", nameof(outputCount));
        }

        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new ArgumentException("Input path is required.", nameof(inputPath));
        }

        var (directory, baseName, extension) = ResolveOutputBase(inputPath, outputPath);
        var resolvedSuffixes = ResolveSuffixes(suffixes, outputCount);

        var paths = new List<string>(outputCount);

        foreach (var suffix in resolvedSuffixes)
        {
            var fileName = $"{baseName}.{suffix}{extension}";
            var path = Path.GetFullPath(Path.Combine(directory, fileName));
            paths.Add(path);
        }

        return paths;
    }

    private static (string directory, string baseName, string extension) ResolveOutputBase(string inputPath, string? outputPath)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            var fullInputPath = Path.GetFullPath(inputPath);
            var inputDirectory = Path.GetDirectoryName(fullInputPath);

            if (string.IsNullOrWhiteSpace(inputDirectory))
            {
                inputDirectory = Directory.GetCurrentDirectory();
            }

            var inputBaseName = Path.GetFileNameWithoutExtension(fullInputPath);

            if (string.IsNullOrWhiteSpace(inputBaseName))
            {
                throw new ArgumentException("Input path must include a file name.", nameof(inputPath));
            }

            return (inputDirectory, inputBaseName, ".pdf");
        }

        var fullOutputPath = Path.GetFullPath(outputPath);
        var outputDirectory = Path.GetDirectoryName(fullOutputPath);

        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = Directory.GetCurrentDirectory();
        }

        var outputBaseName = Path.GetFileNameWithoutExtension(fullOutputPath);
        if (string.IsNullOrWhiteSpace(outputBaseName))
        {
            throw new ArgumentException("Output path must include a file name.", nameof(outputPath));
        }

        var extension = Path.GetExtension(fullOutputPath);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".pdf";
        }

        if (!extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Output path extension must be .pdf.", nameof(outputPath));
        }

        return (outputDirectory, outputBaseName, extension);
    }

    private static IReadOnlyList<string> ResolveSuffixes(IReadOnlyList<string>? suffixes, int outputCount)
    {
        IReadOnlyList<string> resolved = suffixes ??
            Enumerable.Range(1, outputCount)
                .Select(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();

        if (resolved.Count != outputCount)
        {
            throw new ArgumentException(
                $"Suffix count ({resolved.Count}) must match range count ({outputCount}).",
                nameof(suffixes));
        }

        var comparer = StringComparer.OrdinalIgnoreCase;
        var unique = new HashSet<string>(comparer);

        foreach (var suffix in resolved)
        {
            ValidateSuffix(suffix);
            if (!unique.Add(suffix))
            {
                throw new ArgumentException($"Duplicate suffix '{suffix}' is not allowed.", nameof(suffixes));
            }
        }

        return resolved;
    }

    private static void ValidateSuffix(string suffix)
    {
        if (string.IsNullOrWhiteSpace(suffix))
        {
            throw new ArgumentException("Suffix values must be non-empty.");
        }

        if (suffix.Contains('/') || suffix.Contains('\\'))
        {
            throw new ArgumentException($"Suffix '{suffix}' cannot contain path separators.");
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        if (suffix.IndexOfAny(invalidChars) >= 0)
        {
            throw new ArgumentException($"Suffix '{suffix}' contains invalid file name characters.");
        }
    }
}
