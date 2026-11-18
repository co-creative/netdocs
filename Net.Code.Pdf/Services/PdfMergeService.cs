using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Services;

public sealed class PdfMergeService
{
    /// <summary>
    /// Merges <paramref name="inputPaths"/> into <paramref name="outputPath"/>, all or nothing: the merged document
    /// is written to a temporary file next to the output and moved into place only when it is complete. On failure
    /// the temporary file is removed and an existing output file (overwritten with --force) is left untouched.
    /// </summary>
    public void Merge(IReadOnlyList<string> inputPaths, string outputPath)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);

        if (inputPaths.Count < 2)
        {
            throw new ArgumentException("Merge requires at least two input files.", nameof(inputPaths));
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Output path is required.", nameof(outputPath));
        }

        var fullOutputPath = Path.GetFullPath(outputPath);
        var outputDirectory = Path.GetDirectoryName(fullOutputPath);
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        // Same directory as the output, so the final move is a rename on the same volume.
        var temporaryPath = Path.Combine(
            outputDirectory ?? string.Empty,
            $".{Path.GetFileName(fullOutputPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                PdfMerger.Merge(stream, inputPaths.ToArray());
            }

            File.Move(temporaryPath, fullOutputPath, overwrite: true);
        }
        catch
        {
            // Don't leave a partial PDF behind; the output itself was never opened for writing.
            TryDelete(temporaryPath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Keep the original failure; a leftover temporary file is not the output.
        }
    }
}
