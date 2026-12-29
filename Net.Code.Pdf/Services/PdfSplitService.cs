using Net.Code.Pdf.Models;
using Net.Code.Pdf.Templating.IO;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Services;

internal sealed class PdfSplitService
{
    /// <summary>
    /// Writes one PDF per range, all or nothing: the parts are written to temporary files next to the outputs and
    /// moved into place only when every part is complete. Existing outputs are replaced only when
    /// <paramref name="force"/> is true. Cancelling <paramref name="cancellationToken"/> stops the split with an
    /// <see cref="OperationCanceledException"/> and writes nothing.
    /// </summary>
    public IReadOnlyList<string> Split(
        string inputPath,
        IReadOnlyList<PageRange> ranges,
        IReadOnlyList<string> outputPaths,
        bool force = false,
        CancellationToken cancellationToken = default)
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

        cancellationToken.ThrowIfCancellationRequested();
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

        // All or nothing: every part goes to a temporary file next to its output, and they're moved into place only
        // when all of them are complete. On failure no part is written and existing outputs stay untouched.
        using var staging = new StagedOutputFiles(new TemplateFileSystem(), force);
        var writtenFiles = new List<string>(outputPaths.Count);

        for (var i = 0; i < resolvedRanges.Count; i++)
        {
            var range = resolvedRanges[i];
            using var builder = new PdfDocumentBuilder();

            for (var pageNumber = range.Start; pageNumber <= range.End; pageNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PageCopier.Copy(
                    builder,
                    document,
                    pageNumber,
                    page => page >= range.Start && page <= range.End ? page - range.Start + 1 : null);
            }

            var bytes = builder.Build();
            using (var stream = staging.Create(outputPaths[i]))
            {
                stream.Write(bytes);
            }

            writtenFiles.Add(outputPaths[i]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        staging.Commit();

        return writtenFiles;
    }
}
