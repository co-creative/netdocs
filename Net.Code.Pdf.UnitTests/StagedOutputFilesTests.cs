using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.UnitTests;

public class StagedOutputFilesTests
{
    [Fact]
    public void Commit_TargetCreatedAfterStagingWithoutForce_FailsAndKeepsTheTarget()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "out.pdf");

        using (var staging = new StagedOutputFiles(new TemplateFileSystem(), force: false))
        {
            using (var stream = staging.Create(output))
            {
                stream.Write("%PDF-NEW"u8);
            }

            File.WriteAllText(output, "other");

            var exception = Assert.Throws<IOException>(staging.Commit);
            Assert.Contains("--force", exception.Message, StringComparison.Ordinal);
        }

        Assert.Equal("other", File.ReadAllText(output));
        Assert.Equal([output], Directory.GetFiles(scope.Path));
    }

    [Fact]
    public void Commit_TargetCreatedAfterStagingWithForce_ReplacesTheTarget()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "out.pdf");

        using (var staging = new StagedOutputFiles(new TemplateFileSystem(), force: true))
        {
            using (var stream = staging.Create(output))
            {
                stream.Write("%PDF-NEW"u8);
            }

            File.WriteAllText(output, "other");
            staging.Commit();
        }

        Assert.Equal("%PDF-NEW", File.ReadAllText(output));
        Assert.Equal([output], Directory.GetFiles(scope.Path));
    }
}
