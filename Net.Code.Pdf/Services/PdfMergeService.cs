using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Services;

public sealed class PdfMergeService
{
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

        var outputDirectory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        using var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        PdfMerger.Merge(stream, inputPaths.ToArray());
    }
}
