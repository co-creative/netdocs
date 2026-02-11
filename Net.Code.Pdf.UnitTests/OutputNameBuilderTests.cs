using Net.Code.Pdf.IO;

namespace Net.Code.Pdf.UnitTests;

public class OutputNameBuilderTests
{
    [Fact]
    public void BuildSplitOutputPaths_DefaultSuffixes_UsesInputBaseName()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "invoice.pdf");
        File.WriteAllText(input, "x");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(input, null, null, 3);

        Assert.Equal(3, outputPaths.Count);
        Assert.Equal(Path.Combine(scope.Path, "invoice.1.pdf"), outputPaths[0]);
        Assert.Equal(Path.Combine(scope.Path, "invoice.2.pdf"), outputPaths[1]);
        Assert.Equal(Path.Combine(scope.Path, "invoice.3.pdf"), outputPaths[2]);
    }

    [Fact]
    public void BuildSplitOutputPaths_CustomSuffixes_UsesOutputBaseName()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "source.pdf");
        File.WriteAllText(input, "x");
        var output = Path.Combine(scope.Path, "report.pdf");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(
            input,
            output,
            ["a", "b"],
            2);

        Assert.Equal(Path.Combine(scope.Path, "report.a.pdf"), outputPaths[0]);
        Assert.Equal(Path.Combine(scope.Path, "report.b.pdf"), outputPaths[1]);
    }

    [Fact]
    public void BuildSplitOutputPaths_SuffixCountMismatch_Throws()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "source.pdf");
        File.WriteAllText(input, "x");

        var exception = Assert.Throws<ArgumentException>(
            () => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["only"], 2));

        Assert.Contains("Suffix count", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildSplitOutputPaths_DuplicateSuffix_Throws()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "source.pdf");
        File.WriteAllText(input, "x");

        var exception = Assert.Throws<ArgumentException>(
            () => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["dup", "dup"], 2));

        Assert.Contains("Duplicate suffix", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildSplitOutputPaths_NonPdfOutputExtension_Throws()
    {
        using var scope = new TempDirectory();
        var input = Path.Combine(scope.Path, "source.pdf");
        File.WriteAllText(input, "x");

        Assert.Throws<ArgumentException>(
            () => OutputNameBuilder.BuildSplitOutputPaths(input, Path.Combine(scope.Path, "out.txt"), null, 1));
    }
}
