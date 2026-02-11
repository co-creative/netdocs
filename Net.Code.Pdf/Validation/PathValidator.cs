namespace Net.Code.Pdf.Validation;

public static class PathValidator
{
    public static void EnsureInputFilesExist(IEnumerable<string> inputPaths)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);

        foreach (var inputPath in inputPaths)
        {
            if (string.IsNullOrWhiteSpace(inputPath))
            {
                throw new ArgumentException("Input path cannot be empty.", nameof(inputPaths));
            }

            var fullPath = Path.GetFullPath(inputPath);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"Input file was not found: '{fullPath}'.", fullPath);
            }
        }
    }

    public static void EnsureOutputPathsWritable(
        IReadOnlyList<string> outputPaths,
        bool force,
        IEnumerable<string>? disallowedPaths = null)
    {
        ArgumentNullException.ThrowIfNull(outputPaths);

        if (outputPaths.Count == 0)
        {
            throw new ArgumentException("At least one output path is required.", nameof(outputPaths));
        }

        var comparer = StringComparer.OrdinalIgnoreCase;
        var normalizedOutputs = new List<string>(outputPaths.Count);
        var outputSet = new HashSet<string>(comparer);

        foreach (var outputPath in outputPaths)
        {
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new ArgumentException("Output path cannot be empty.", nameof(outputPaths));
            }

            var normalizedOutputPath = Path.GetFullPath(outputPath);

            if (!outputSet.Add(normalizedOutputPath))
            {
                throw new ArgumentException($"Duplicate output path is not allowed: '{normalizedOutputPath}'.", nameof(outputPaths));
            }

            normalizedOutputs.Add(normalizedOutputPath);
        }

        HashSet<string>? normalizedDisallowed = null;

        if (disallowedPaths is not null)
        {
            normalizedDisallowed = disallowedPaths
                .Select(Path.GetFullPath)
                .ToHashSet(comparer);

            foreach (var outputPath in normalizedOutputs)
            {
                if (normalizedDisallowed.Contains(outputPath))
                {
                    throw new InvalidOperationException($"Output path cannot overwrite an input file: '{outputPath}'.");
                }
            }
        }

        if (force)
        {
            return;
        }

        foreach (var outputPath in normalizedOutputs)
        {
            if (File.Exists(outputPath))
            {
                throw new IOException($"Output file already exists: '{outputPath}'. Use --force to overwrite.");
            }
        }
    }
}
