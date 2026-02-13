using Net.Code.Pdf.IO;

namespace Net.Code.Pdf.UnitTests;

public class OutputNameBuilderTests
{
    [Fact]
    public void BuildSplitOutputPaths_DefaultSuffixes_UsesInputBaseName()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "invoice.pdf");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(input, null, null, 3);

        Assert.Equal(3, outputPaths.Count);
        Assert.Equal(Path.GetFullPath(Path.Combine(basePath, "invoice.1.pdf")), outputPaths[0]);
        Assert.Equal(Path.GetFullPath(Path.Combine(basePath, "invoice.2.pdf")), outputPaths[1]);
        Assert.Equal(Path.GetFullPath(Path.Combine(basePath, "invoice.3.pdf")), outputPaths[2]);
    }

    [Fact]
    public void BuildSplitOutputPaths_CustomSuffixes_UsesOutputBaseName()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "source.pdf");
        var output = Path.Combine(basePath, "report.pdf");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(
            input,
            output,
            ["a", "b"],
            2);

        Assert.Equal(Path.GetFullPath(Path.Combine(basePath, "report.a.pdf")), outputPaths[0]);
        Assert.Equal(Path.GetFullPath(Path.Combine(basePath, "report.b.pdf")), outputPaths[1]);
    }

    [Fact]
    public void BuildSplitOutputPaths_SuffixCountMismatch_Throws()
    {
        var input = Path.Combine(Path.GetTempPath(), "netpdf-unit", "source.pdf");

        var exception = Assert.Throws<ArgumentException>(
            () => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["only"], 2));

        Assert.Contains("Suffix count", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildSplitOutputPaths_DuplicateSuffix_Throws()
    {
        var input = Path.Combine(Path.GetTempPath(), "netpdf-unit", "source.pdf");

        var exception = Assert.Throws<ArgumentException>(
            () => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["dup", "dup"], 2));

        Assert.Contains("Duplicate suffix", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildSplitOutputPaths_NonPdfOutputExtension_Throws()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "source.pdf");

        Assert.Throws<ArgumentException>(
            () => OutputNameBuilder.BuildSplitOutputPaths(input, Path.Combine(basePath, "out.txt"), null, 1));
    }
}
