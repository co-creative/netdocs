namespace Net.Code.Pdf.Templating.IO;

/// <summary>
/// Writes a set of output files all or nothing. <see cref="Create"/> opens a temporary file next to each output (same
/// directory, so the final move is a rename on the same volume); <see cref="Commit"/> moves them all into place once
/// every one of them is complete. Disposing without committing deletes the temporary files, so a failure leaves
/// existing output files (overwritten with <c>--force</c>) untouched and no partial files behind. Without
/// <c>force</c>, <see cref="Commit"/> never replaces an existing file, also not one that appeared after the
/// up-front existence check.
/// </summary>
/// <remarks>
/// The moves in <see cref="Commit"/> are atomic per file, not for the set: if a move itself fails (for example
/// because an output is locked), the outputs moved before it stay replaced and the rest stay untouched.
/// </remarks>
internal sealed class StagedOutputFiles : IDisposable
{
    private readonly ITemplateFileSystem _fileSystem;
    private readonly List<(string TemporaryPath, string OutputPath)> _staged = [];
    private readonly bool _force;
    private bool _committed;

    /// <param name="fileSystem">The file system to write to.</param>
    /// <param name="force">Whether <see cref="Commit"/> may replace existing output files.</param>
    public StagedOutputFiles(ITemplateFileSystem fileSystem, bool force)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _force = force;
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

    /// <summary>
    /// Moves every staged file into place. Existing outputs are replaced only with <c>force</c>; otherwise an
    /// existing output fails the commit with an <see cref="IOException"/> and is left untouched.
    /// </summary>
    public void Commit()
    {
        ObjectDisposedException.ThrowIf(_committed, this);
        _committed = true;

        foreach (var (temporaryPath, outputPath) in _staged)
        {
            if (!_force && _fileSystem.FileExists(outputPath))
            {
                throw AlreadyExists(outputPath, inner: null);
            }

            try
            {
                _fileSystem.MoveFile(temporaryPath, outputPath, overwrite: _force);
            }
            catch (IOException ex) when (!_force && _fileSystem.FileExists(outputPath))
            {
                // Appeared between the check and the move; the OS message differs per platform.
                throw AlreadyExists(outputPath, ex);
            }
        }
    }

    private static IOException AlreadyExists(string outputPath, Exception? inner) =>
        new($"Output file already exists: '{outputPath}'. Use --force to overwrite.", inner);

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
