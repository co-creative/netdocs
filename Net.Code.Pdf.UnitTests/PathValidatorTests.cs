using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.UnitTests;

public class PathValidatorTests
{
    [Fact]
    public void EnsureInputFilesExist_MissingFile_Throws()
    {
        using var scope = new TempDirectory();
        var missing = Path.Combine(scope.Path, "missing.pdf");

        Assert.Throws<FileNotFoundException>(() => PathValidator.EnsureInputFilesExist([missing]));
    }

    [Fact]
    public void EnsureOutputPathsWritable_ExistingOutputWithoutForce_Throws()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "out.pdf");
        File.WriteAllText(output, "x");

        Assert.Throws<IOException>(() => PathValidator.EnsureOutputPathsWritable([output], force: false));
    }

    [Fact]
    public void EnsureOutputPathsWritable_ExistingOutputWithForce_Allows()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "out.pdf");
        File.WriteAllText(output, "x");

        PathValidator.EnsureOutputPathsWritable([output], force: true);
    }

    [Fact]
    public void EnsureOutputPathsWritable_DisallowedInputPath_Throws()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "input.pdf");
        File.WriteAllText(input, "x");

        Assert.Throws<InvalidOperationException>(
            () => PathValidator.EnsureOutputPathsWritable([input], force: true, [input]));
    }

    [Fact]
    public void EnsureOutputPathsWritable_DuplicateOutputPath_Throws()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "out.pdf");

        Assert.Throws<ArgumentException>(
            () => PathValidator.EnsureOutputPathsWritable([output, output], force: true));
    }
}
