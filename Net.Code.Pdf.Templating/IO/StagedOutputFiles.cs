namespace Net.Code.Pdf.Templating.IO;

/// <summary>
/// Writes a set of output files all or nothing. <see cref="Create"/> opens a temporary file next to each output (same
/// directory, so the final move is a rename on the same volume); <see cref="Commit"/> moves them all into place once
/// every one of them is complete. Disposing without committing deletes the temporary files, so a failure leaves
/// existing output files (overwritten with <c>--force</c>) untouched and no partial files behind.
/// </summary>
/// <remarks>
/// The moves in <see cref="Commit"/> are atomic per file, not for the set: if a move itself fails (for example
/// because an output is locked), the outputs moved before it stay replaced and the rest stay untouched.
/// </remarks>
internal sealed class StagedOutputFiles : IDisposable
{
    private readonly ITemplateFileSystem _fileSystem;
    private readonly List<(string TemporaryPath, string OutputPath)> _staged = [];
    private bool _committed;

    public StagedOutputFiles(ITemplateFileSystem fileSystem)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
    }

    /// <summary>Opens a new temporary file that <see cref="Commit"/> moves to <paramref name="outputPath"/>.</summary>
    public Stream Create(string outputPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ObjectDisposedException.ThrowIf(_committed, this);

        var fullOutputPath = _fileSystem.GetFullPath(outputPath);
        var outputDirectory = _fileSystem.GetDirectoryName(fullOutputPath);
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            _fileSystem.CreateDirectory(outputDirectory);
        }

        var temporaryPath = Path.Combine(
            outputDirectory ?? string.Empty,
            $".{Path.GetFileName(fullOutputPath)}.{Guid.NewGuid():N}.tmp");

        // Registered before it's opened, so Dispose removes it whatever happens next.
        _staged.Add((temporaryPath, fullOutputPath));
        return _fileSystem.OpenWrite(temporaryPath);
    }

    /// <summary>Moves every staged file into place, replacing existing outputs.</summary>
    public void Commit()
    {
        ObjectDisposedException.ThrowIf(_committed, this);
        _committed = true;

        foreach (var (temporaryPath, outputPath) in _staged)
        {
            _fileSystem.MoveFile(temporaryPath, outputPath, overwrite: true);
        }
    }

    /// <summary>Deletes the temporary files that weren't moved into place.</summary>
    public void Dispose()
    {
        foreach (var (temporaryPath, _) in _staged)
        {
            try
            {
                if (_fileSystem.FileExists(temporaryPath))
                {
                    _fileSystem.DeleteFile(temporaryPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep the original failure; a leftover temporary file is not an output.
            }
        }

        _staged.Clear();
        _committed = true;
    }
}
