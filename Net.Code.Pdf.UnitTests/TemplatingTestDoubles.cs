using System.Text;
using Net.Code.Pdf.Templating.IO;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;

namespace Net.Code.Pdf.UnitTests;

internal sealed class StubRenderer : IDocumentTemplateRenderer
{
    public List<RenderCall> RenderCalls { get; } = [];

    public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
    {
        RenderCalls.Add(new RenderCall(spec, assetBaseDirectory));
        var bytes = Encoding.ASCII.GetBytes("%PDF-STUB");
        output.Write(bytes, 0, bytes.Length);
    }
}

internal sealed class ThrowingRenderer : IDocumentTemplateRenderer
{
    public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
    {
        output.Write(Encoding.ASCII.GetBytes("%PDF-PARTIAL"));
        throw new InvalidOperationException("Renderer failed.");
    }
}

/// <summary>Renders like <see cref="StubRenderer"/>, but fails half-way through the given (1-based) call.</summary>
internal sealed class FailingOnCallRenderer(int failingCall) : IDocumentTemplateRenderer
{
    private int _calls;

    public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
    {
        output.Write(Encoding.ASCII.GetBytes("%PDF-STUB"));
        if (++_calls == failingCall)
        {
            throw new InvalidOperationException($"Renderer failed on call {_calls}.");
        }
    }
}

/// <summary>Renders like <see cref="StubRenderer"/> and runs <paramref name="onRender"/> on every call.</summary>
internal sealed class CallbackRenderer(Action onRender) : IDocumentTemplateRenderer
{
    public void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null)
    {
        output.Write(Encoding.ASCII.GetBytes("%PDF-STUB"));
        onRender();
    }
}

internal sealed record RenderCall(DocumentTemplateSpec Spec, string? AssetBaseDirectory);

internal sealed class InMemoryTemplateFileSystem : ITemplateFileSystem
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);

    public InMemoryTemplateFileSystem(string currentDirectory)
    {
        CurrentDirectory = NormalizePath(currentDirectory);
        CreateDirectory(CurrentDirectory);
    }

    public string CurrentDirectory { get; }

    public string GetFullPath(string path) => NormalizePath(path);

    public string? GetDirectoryName(string path) => Path.GetDirectoryName(path);

    public bool FileExists(string path) => _files.ContainsKey(NormalizePath(path));

    public bool DirectoryExists(string path) => _directories.Contains(NormalizePath(path));

    public IEnumerable<string> EnumerateFiles(string path)
    {
        var directory = NormalizePath(path);
        return _files.Keys.Where(file => string.Equals(Path.GetDirectoryName(file), directory, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public void CreateDirectory(string path)
    {
        var normalized = NormalizePath(path);
        var current = normalized;

        while (!string.IsNullOrWhiteSpace(current) && _directories.Add(current))
        {
            current = Path.GetDirectoryName(current) ?? string.Empty;
        }
    }

    /// <summary>The names of the files that were opened for reading, in order.</summary>
    public List<string> Opened { get; } = [];

    public Stream OpenRead(string path)
    {
        Opened.Add(Path.GetFileName(path));
        return new MemoryStream(_files[NormalizePath(path)], writable: false);
    }

    public Stream OpenWrite(string path)
    {
        var normalized = NormalizePath(path);
        var directory = Path.GetDirectoryName(normalized);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            CreateDirectory(directory);
        }

        return new CapturingMemoryStream(bytes => _files[normalized] = bytes);
    }

    public void DeleteFile(string path) => _files.Remove(NormalizePath(path));

    public void DeleteDirectory(string path)
    {
        var normalized = NormalizePath(path);
        var prefix = normalized.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (_files.Keys.Any(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
            _directories.Any(d => d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            throw new IOException($"Directory is not empty: '{normalized}'.");
        }

        _directories.Remove(normalized);
    }

    public void MoveFile(string sourcePath, string destinationPath, bool overwrite)
    {
        var source = NormalizePath(sourcePath);
        var destination = NormalizePath(destinationPath);

        if (!_files.TryGetValue(source, out var bytes))
        {
            throw new FileNotFoundException($"File not found: '{source}'.", source);
        }

        if (!overwrite && _files.ContainsKey(destination))
        {
            throw new IOException($"File already exists: '{destination}'.");
        }

        _files[destination] = bytes;
        _files.Remove(source);
    }

    /// <summary>Every file, by full path.</summary>
    public IReadOnlyCollection<string> Files => _files.Keys;

    public byte[] ReadFile(string path) => _files[NormalizePath(path)];

    public void SeedFile(string path, byte[]? bytes = null)
    {
        var normalized = NormalizePath(path);
        var directory = Path.GetDirectoryName(normalized);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            CreateDirectory(directory);
        }

        _files[normalized] = bytes ?? [];
    }

    public string NormalizePath(string path)
    {
        if (Path.IsPathRooted(path))
        {
            return Path.GetFullPath(path);
        }

        return Path.GetFullPath(path, CurrentDirectory);
    }

    private sealed class CapturingMemoryStream(Action<byte[]> onDispose) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                onDispose(ToArray());
            }

            base.Dispose(disposing);
        }
    }
}

/// <summary>
/// Delegates to an <see cref="InMemoryTemplateFileSystem"/>, but fails moving a temporary (<c>.tmp</c>) file to
/// <paramref name="failingDestination"/>.
/// </summary>
internal sealed class FailingMoveFileSystem(InMemoryTemplateFileSystem inner, string failingDestination) : ITemplateFileSystem
{
    public string CurrentDirectory => inner.CurrentDirectory;

    public string GetFullPath(string path) => inner.GetFullPath(path);

    public string? GetDirectoryName(string path) => inner.GetDirectoryName(path);

    public bool FileExists(string path) => inner.FileExists(path);

    public bool DirectoryExists(string path) => inner.DirectoryExists(path);

    public IEnumerable<string> EnumerateFiles(string path) => inner.EnumerateFiles(path);

    public void CreateDirectory(string path) => inner.CreateDirectory(path);

    public Stream OpenRead(string path) => inner.OpenRead(path);

    public Stream OpenWrite(string path) => inner.OpenWrite(path);

    public void DeleteFile(string path) => inner.DeleteFile(path);

    public void DeleteDirectory(string path) => inner.DeleteDirectory(path);

    public void MoveFile(string sourcePath, string destinationPath, bool overwrite)
    {
        if (sourcePath.EndsWith(".tmp", StringComparison.Ordinal) &&
            inner.NormalizePath(destinationPath).Equals(inner.NormalizePath(failingDestination), StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException($"The process cannot access the file '{destinationPath}'.");
        }

        inner.MoveFile(sourcePath, destinationPath, overwrite);
    }
}
