using Net.Code.Pdf.Templating.IO;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Services;

internal sealed class PdfMergeService
{
    private readonly Action? _pageCopied;

    public PdfMergeService()
    {
    }

    /// <summary>Calls <paramref name="pageCopied"/> after every copied page (tests cancel from it).</summary>
    internal PdfMergeService(Action? pageCopied)
    {
        _pageCopied = pageCopied;
    }

    /// <summary>
    /// Merges <paramref name="inputPaths"/> into <paramref name="outputPath"/>, all or nothing: the merged document
    /// is written to a temporary file next to the output and moved into place only when it is complete. On failure
    /// the temporary file is removed and an existing output file is left untouched. An existing output file is
    /// replaced only when <paramref name="force"/> is true. <paramref name="cancellationToken"/> is checked before
    /// every input and every page and before the commit; cancelling throws an <see cref="OperationCanceledException"/>
    /// and writes nothing.
    /// </summary>
    public void Merge(
        IReadOnlyList<string> inputPaths,
        string outputPath,
        bool force = false,
        CancellationToken cancellationToken = default)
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

        cancellationToken.ThrowIfCancellationRequested();

        // The sources stay open until the builder has written the merged document.
        var documents = new List<PdfDocument>(inputPaths.Count);
        try
        {
            using var merged = new MemoryStream();

            // Objects with the same content (a logo, a font subset) are written once for all inputs.
            using (var builder = new PdfDocumentBuilder(merged, disposeStream: false, PdfWriterType.ObjectInMemoryDedup, tokenWriter: new DistinctPagesTokenWriter()))
            {
                var pagesBefore = 0;
                foreach (var inputPath in inputPaths)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var document = PdfDocument.Open(inputPath);
                    documents.Add(document);
                    var offset = pagesBefore;
                    pagesBefore += document.NumberOfPages;

                    for (var pageNumber = 1; pageNumber <= document.NumberOfPages; pageNumber++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        PageCopier.Copy(builder, document, pageNumber, page => page + offset);
                        _pageCopied?.Invoke();
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                builder.Build();
            }

            // The output itself is never opened for writing: on failure staging deletes the temporary file.
            using var staging = new StagedOutputFiles(new TemplateFileSystem(), force);
            using (var stream = staging.Create(Path.GetFullPath(outputPath)))
            {
                merged.WriteTo(stream);
            }

            cancellationToken.ThrowIfCancellationRequested();
            staging.Commit();
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }
}
