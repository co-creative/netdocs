using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.UnitTests;

public sealed class PathValidatorTests
{
    // A rooted base that has the same shape on every OS; nothing is written there.
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");

    [Fact]
    public void EnsureInputFilesExist_MissingFile_Throws()
    {
        var fileSystem = new FakePathValidatorFileSystem();
        var missing = V("missing.pdf");

        Assert.Throws<FileNotFoundException>(() => PathValidator.EnsureInputFilesExist([missing], fileSystem));
    }

    [Fact]
    public void EnsureOutputPathsWritable_ExistingOutputWithoutForce_Throws()
    {
        var fileSystem = new FakePathValidatorFileSystem();
        var output = V("out.pdf");
        fileSystem.SeedFile(output);

        Assert.Throws<IOException>(() => PathValidator.EnsureOutputPathsWritable([output], force: false, fileSystem));
    }

    [Fact]
    public void EnsureOutputPathsWritable_ExistingOutputWithForce_Allows()
    {
        var fileSystem = new FakePathValidatorFileSystem();
        var output = V("out.pdf");
        fileSystem.SeedFile(output);

        PathValidator.EnsureOutputPathsWritable([output], force: true, fileSystem);
    }

    [Fact]
    public void EnsureOutputPathsWritable_DisallowedInputPath_Throws()
    {
        var fileSystem = new FakePathValidatorFileSystem();
        var input = V("input.pdf");

        Assert.Throws<InvalidOperationException>(
            () => PathValidator.EnsureOutputPathsWritable([input], force: true, fileSystem, [input]));
    }

    [Fact]
    public void EnsureOutputPathsWritable_DuplicateOutputPath_Throws()
    {
        var fileSystem = new FakePathValidatorFileSystem();
        var output = V("out.pdf");

        Assert.Throws<ArgumentException>(
            () => PathValidator.EnsureOutputPathsWritable([output, output], force: true, fileSystem));
    }

    private static string V(string fileName) => Path.Combine(Root, fileName);

    private sealed class FakePathValidatorFileSystem : IPathValidatorFileSystem
    {
        private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);

        public string GetFullPath(string path) => Path.GetFullPath(path);

        public bool FileExists(string path) => _files.Contains(GetFullPath(path));

        public void SeedFile(string path) => _files.Add(GetFullPath(path));
    }
}
