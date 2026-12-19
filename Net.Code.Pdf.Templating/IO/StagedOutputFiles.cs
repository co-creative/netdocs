namespace Net.Code.Pdf.Templating.IO;

/// <summary>
/// Writes a set of output files all or nothing. <see cref="Create"/> opens a temporary file next to each output (same
/// directory, so the final move is a rename on the same volume); <see cref="Commit"/> moves them all into place once
/// every one of them is complete. Without <c>force</c>, <see cref="Commit"/> never replaces an existing file, also not
/// one that appeared after the up-front existence check.
/// </summary>
/// <remarks>
/// <para>
/// With <c>force</c>, <see cref="Commit"/> first moves an existing output aside to a backup next to it. If any move
/// fails, it moves the outputs it already placed back out, restores the backups, and fails. Disposing without a
/// successful commit deletes the temporary files and removes the directories that <see cref="Create"/> created (only
/// when they are empty). So a failure leaves existing outputs unchanged and no new outputs, temporary files or
/// created directories behind.
/// </para>
/// <para>
/// The rollback is best effort, not crash-safe: if the process is killed during <see cref="Commit"/>, or a restore
/// itself fails, a backup file (<c>.&lt;name&gt;.&lt;id&gt;.bak</c>) can remain next to the output.
/// </para>
/// </remarks>
internal sealed class StagedOutputFiles : IDisposable
{
    private readonly ITemplateFileSystem _fileSystem;
    private readonly bool _force;
    private readonly List<(string TemporaryPath, string OutputPath)> _staged = [];
    private readonly List<string> _createdDirectories = [];
    private readonly List<string> _deletions = [];
    private bool _committed;
    private bool _succeeded;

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
            CreateDirectory(outputDirectory);
        }

        var temporaryPath = SiblingPath(fullOutputPath, "tmp");

        // Registered before it's opened, so Dispose removes it whatever happens next.
        _staged.Add((temporaryPath, fullOutputPath));
        return _fileSystem.OpenWrite(temporaryPath);
    }

    /// <summary>
    /// Deletes <paramref name="path"/> in <see cref="Commit"/>, together with the moves: when the commit fails the
    /// file is restored. A file that doesn't exist at the commit is skipped.
    /// </summary>
    public void Delete(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ObjectDisposedException.ThrowIf(_committed, this);
        _deletions.Add(_fileSystem.GetFullPath(path));
    }

    /// <summary>
    /// Moves every staged file into place, after moving the files to delete aside. Existing outputs are replaced only with <c>force</c>; otherwise an
    /// existing output fails the commit with an <see cref="IOException"/>. On any failure the outputs are restored
    /// to what they were before the commit.
    /// </summary>
    public void Commit()
    {
        ObjectDisposedException.ThrowIf(_committed, this);
        _committed = true;

        var replaced = new List<(string OutputPath, string BackupPath)>();
        var placed = new List<string>();
        try
        {
            foreach (var path in _deletions)
            {
                if (_fileSystem.FileExists(path))
                {
                    var backupPath = SiblingPath(path, "bak");
                    _fileSystem.MoveFile(path, backupPath, overwrite: false);
                    replaced.Add((path, backupPath));
                }
            }

            foreach (var (temporaryPath, outputPath) in _staged)
            {
                if (_fileSystem.FileExists(outputPath))
                {
                    if (!_force)
                    {
                        throw AlreadyExists(outputPath, inner: null);
                    }

                    var backupPath = SiblingPath(outputPath, "bak");
                    _fileSystem.MoveFile(outputPath, backupPath, overwrite: false);
                    replaced.Add((outputPath, backupPath));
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

                placed.Add(outputPath);
            }
        }
        catch
        {
            Restore(placed, replaced);
            Cleanup();
            throw;
        }

        _succeeded = true;
        foreach (var (_, backupPath) in replaced)
        {
            BestEffort(() => _fileSystem.DeleteFile(backupPath));
        }
    }

    /// <summary>
    /// Without a successful <see cref="Commit"/>: deletes the temporary files and removes the (empty) directories
    /// that <see cref="Create"/> created.
    /// </summary>
    public void Dispose()
    {
        if (!_succeeded)
        {
            Cleanup();
        }

        _staged.Clear();
        _createdDirectories.Clear();
        _deletions.Clear();
        _committed = true;
    }

    private void CreateDirectory(string directory)
    {
        // Record the missing ancestors (deepest first) before creating them, so a failure removes exactly those.
        var missing = new List<string>();
        for (var current = directory;
             !string.IsNullOrWhiteSpace(current) && !_fileSystem.DirectoryExists(current);
             current = _fileSystem.GetDirectoryName(current))
        {
            missing.Add(current);
        }

        _fileSystem.CreateDirectory(directory);
        missing.Reverse();
        _createdDirectories.AddRange(missing);
    }

    private void Restore(List<string> placed, List<(string OutputPath, string BackupPath)> replaced)
    {
        for (var i = placed.Count - 1; i >= 0; i--)
        {
            var outputPath = placed[i];
            BestEffort(() => _fileSystem.DeleteFile(outputPath));
        }

        for (var i = replaced.Count - 1; i >= 0; i--)
        {
            var (outputPath, backupPath) = replaced[i];
            BestEffort(() => _fileSystem.MoveFile(backupPath, outputPath, overwrite: true));
        }
    }

    private void Cleanup()
    {
        foreach (var (temporaryPath, _) in _staged)
        {
            BestEffort(() =>
            {
                if (_fileSystem.FileExists(temporaryPath))
                {
                    _fileSystem.DeleteFile(temporaryPath);
                }
            });
        }

        // Deepest first; a directory that isn't empty (someone else's files) stays.
        for (var i = _createdDirectories.Count - 1; i >= 0; i--)
        {
            var directory = _createdDirectories[i];
            BestEffort(() => _fileSystem.DeleteDirectory(directory));
        }

        _staged.Clear();
        _createdDirectories.Clear();
    }

    private static void BestEffort(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Keep the original failure; a leftover temporary file or directory is not an output.
        }
    }

    private static string SiblingPath(string outputPath, string extension) =>
        Path.Combine(
            Path.GetDirectoryName(outputPath) ?? string.Empty,
            $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.{extension}");

    private static IOException AlreadyExists(string outputPath, Exception? inner) =>
        new($"Output file already exists: '{outputPath}'. Use --force to overwrite.", inner);
}
