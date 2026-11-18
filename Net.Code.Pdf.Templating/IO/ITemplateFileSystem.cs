namespace Net.Code.Pdf.Templating.IO;

public interface ITemplateFileSystem
{
    string CurrentDirectory { get; }

    string GetFullPath(string path);

    string? GetDirectoryName(string path);

    bool FileExists(string path);

    bool DirectoryExists(string path);

    void CreateDirectory(string path);

    Stream OpenRead(string path);

    Stream OpenWrite(string path);

    void DeleteFile(string path);
}
