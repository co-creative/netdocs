using Net.Code.Pdf.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Services;

public sealed class PdfSplitService
{
    public IReadOnlyList<string> Split(
        string inputPath,
        IReadOnlyList<PageRange> ranges,
        IReadOnlyList<string> outputPaths)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new ArgumentException("Input path is required.", nameof(inputPath));
        }

        ArgumentNullException.ThrowIfNull(ranges);
        ArgumentNullException.ThrowIfNull(outputPaths);

        if (ranges.Count == 0)
        {
            throw new ArgumentException("At least one page range is required.", nameof(ranges));
        }

        if (ranges.Count != outputPaths.Count)
        {
            throw new ArgumentException("Range count must match output path count.", nameof(outputPaths));
        }

        using var document = PdfDocument.Open(inputPath);

        var resolvedRanges = new List<PageRange>(ranges.Count);

        foreach (var range in ranges)
        {
            if (range.Start <= 0)
            {
                throw new ArgumentException($"Range '{range}' has an invalid start page.", nameof(ranges));
            }

            var resolvedEnd = range.End == int.MaxValue ? document.NumberOfPages : range.End;

            if (range.Start > document.NumberOfPages || resolvedEnd > document.NumberOfPages)
            {
                throw new ArgumentException(
                    $"Range '{range}' is outside the document page count ({document.NumberOfPages}).",
                    nameof(ranges));
            }

            if (range.Start > resolvedEnd)
            {
                throw new ArgumentException(
                    $"Range '{range}' resolves to an empty page set for this document.",
                    nameof(ranges));
            }

            resolvedRanges.Add(new PageRange(range.Start, resolvedEnd));
        }

        var writtenFiles = new List<string>(outputPaths.Count);

        for (var i = 0; i < resolvedRanges.Count; i++)
        {
            var range = resolvedRanges[i];
            var outputPath = outputPaths[i];

            var outputDirectory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            using var builder = new PdfDocumentBuilder();

            for (var pageNumber = range.Start; pageNumber <= range.End; pageNumber++)
            {
                builder.AddPage(document, pageNumber);
            }

            var bytes = builder.Build();
            File.WriteAllBytes(outputPath, bytes);
            writtenFiles.Add(outputPath);
        }

        return writtenFiles;
    }
}
