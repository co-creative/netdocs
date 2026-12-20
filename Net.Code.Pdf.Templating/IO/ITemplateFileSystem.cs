namespace Net.Code.Pdf.Templating.IO;

internal interface ITemplateFileSystem
{
    string CurrentDirectory { get; }

    string GetFullPath(string path);

    string? GetDirectoryName(string path);

    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>The full paths of the files directly in <paramref name="path"/>; none when it doesn't exist.</summary>
    IEnumerable<string> EnumerateFiles(string path);

    void CreateDirectory(string path);

    Stream OpenRead(string path);

    Stream OpenWrite(string path);

    void DeleteFile(string path);

    /// <summary>
    /// Deletes the directory <paramref name="path"/> if it is empty; throws an <see cref="IOException"/> when it isn't.
    /// Used to remove the directories a failed write created.
    /// </summary>
    void DeleteDirectory(string path);

    /// <summary>
    /// Moves (renames) <paramref name="sourcePath"/> to <paramref name="destinationPath"/>, replacing an existing
    /// destination when <paramref name="overwrite"/> is true. Used to move a completely written temporary file into place.
    /// </summary>
    void MoveFile(string sourcePath, string destinationPath, bool overwrite);
}
