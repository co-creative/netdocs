using Net.Code.Pdf.IO;

namespace Net.Code.Pdf.UnitTests;

public class OutputNameBuilderTests
{
    [Test]
    public async Task BuildSplitOutputPaths_DefaultSuffixes_UsesInputBaseName()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "invoice.pdf");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(input, null, null, 3);

        await Assert.That(outputPaths.Count).IsEqualTo(3);
        await Assert.That(outputPaths[0]).IsEqualTo(Path.GetFullPath(Path.Combine(basePath, "invoice.1.pdf")));
        await Assert.That(outputPaths[1]).IsEqualTo(Path.GetFullPath(Path.Combine(basePath, "invoice.2.pdf")));
        await Assert.That(outputPaths[2]).IsEqualTo(Path.GetFullPath(Path.Combine(basePath, "invoice.3.pdf")));
    }

    [Test]
    public async Task BuildSplitOutputPaths_CustomSuffixes_UsesOutputBaseName()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "source.pdf");
        var output = Path.Combine(basePath, "report.pdf");

        var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(
            input,
            output,
            ["a", "b"],
            2);

        await Assert.That(outputPaths[0]).IsEqualTo(Path.GetFullPath(Path.Combine(basePath, "report.a.pdf")));
        await Assert.That(outputPaths[1]).IsEqualTo(Path.GetFullPath(Path.Combine(basePath, "report.b.pdf")));
    }

    [Test]
    public async Task BuildSplitOutputPaths_SuffixCountMismatch_Throws()
    {
        var input = Path.Combine(Path.GetTempPath(), "netpdf-unit", "source.pdf");

        var exception = Assert.ThrowsExactly<ArgumentException>(() => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["only"], 2));

        await Assert.That(exception.Message).Contains("Suffix count", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task BuildSplitOutputPaths_DuplicateSuffix_Throws()
    {
        var input = Path.Combine(Path.GetTempPath(), "netpdf-unit", "source.pdf");

        var exception = Assert.ThrowsExactly<ArgumentException>(() => OutputNameBuilder.BuildSplitOutputPaths(input, null, ["dup", "dup"], 2));

        await Assert.That(exception.Message).Contains("Duplicate suffix", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public void BuildSplitOutputPaths_NonPdfOutputExtension_Throws()
    {
        var basePath = Path.Combine(Path.GetTempPath(), "netpdf-unit");
        var input = Path.Combine(basePath, "source.pdf");

        Assert.ThrowsExactly<ArgumentException>(() => OutputNameBuilder.BuildSplitOutputPaths(input, Path.Combine(basePath, "out.txt"), null, 1));
    }
}
