using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.UnitTests;

public sealed class StagedOutputFilesTests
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

    [Fact]
    public void Commit_SecondOfThreeMovesFails_RestoresReplacedOutputsAndLeavesNoTemporaryFiles()
    {
        var memory = new InMemoryTemplateFileSystem(Root);
        string[] outputs = [V("out", "a.pdf"), V("out", "b.pdf"), V("out", "c.pdf")];
        memory.SeedFile(outputs[0], "%PDF-OLD-A"u8.ToArray());
        memory.SeedFile(outputs[1], "%PDF-OLD-B"u8.ToArray());
        var fileSystem = new FailingMoveFileSystem(memory, outputs[1]);

        using (var staging = new StagedOutputFiles(fileSystem, force: true))
        {
            Stage(staging, outputs);

            Assert.Throws<IOException>(staging.Commit);
        }

        Assert.Equal("%PDF-OLD-A"u8.ToArray(), memory.ReadFile(outputs[0]));
        Assert.Equal("%PDF-OLD-B"u8.ToArray(), memory.ReadFile(outputs[1]));
        Assert.False(memory.FileExists(outputs[2]));
        Assert.Equal([outputs[0], outputs[1]], memory.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)).Order());
    }

    [Fact]
    public void Commit_WithDeletions_DeletesTheFilesAndSkipsMissingOnes()
    {
        var memory = new InMemoryTemplateFileSystem(Root);
        memory.SeedFile(V("out", "old.svg"), "old"u8.ToArray());

        using (var staging = new StagedOutputFiles(memory, force: true))
        {
            Stage(staging, [V("out", "new.svg")]);
            staging.Delete(V("out", "old.svg"));
            staging.Delete(V("out", "missing.svg"));
            staging.Commit();
        }

        Assert.Equal([V("out", "new.svg")], memory.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Commit_MoveFailsAfterADeletion_RestoresTheDeletedFile()
    {
        var memory = new InMemoryTemplateFileSystem(Root);
        string[] outputs = [V("out", "a.svg"), V("out", "b.svg")];
        memory.SeedFile(V("out", "old.svg"), "old"u8.ToArray());
        var fileSystem = new FailingMoveFileSystem(memory, outputs[1]);

        using (var staging = new StagedOutputFiles(fileSystem, force: true))
        {
            Stage(staging, outputs);
            staging.Delete(V("out", "old.svg"));

            Assert.Throws<IOException>(staging.Commit);
        }

        Assert.Equal("old"u8.ToArray(), memory.ReadFile(V("out", "old.svg")));
        Assert.Equal([V("out", "old.svg")], memory.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Commit_MoveFails_RemovesTheDirectoriesItCreated()
    {
        var memory = new InMemoryTemplateFileSystem(Root);
        string[] outputs = [V("new", "sub", "a.pdf"), V("new", "sub", "b.pdf"), V("new", "sub", "c.pdf")];
        var fileSystem = new FailingMoveFileSystem(memory, outputs[1]);

        using (var staging = new StagedOutputFiles(fileSystem, force: false))
        {
            Stage(staging, outputs);

            Assert.Throws<IOException>(staging.Commit);
        }

        Assert.DoesNotContain(memory.Files, f => f.StartsWith(V("new"), StringComparison.OrdinalIgnoreCase));
        Assert.False(memory.DirectoryExists(V("new")));
        Assert.True(memory.DirectoryExists(Root));
    }

    [Fact]
    public void Dispose_WithoutCommit_RemovesTheDirectoriesItCreatedButKeepsExistingOnes()
    {
        using var scope = new TempDirectory();
        var existing = Path.Combine(scope.Path, "existing");
        Directory.CreateDirectory(existing);

        using (var staging = new StagedOutputFiles(new TemplateFileSystem(), force: false))
        {
            Stage(staging, [Path.Combine(existing, "a.pdf"), Path.Combine(scope.Path, "new", "sub", "b.pdf")]);
        }

        Assert.True(Directory.Exists(existing));
        Assert.Empty(Directory.GetFiles(existing));
        Assert.False(Directory.Exists(Path.Combine(scope.Path, "new")));
    }

    [Fact]
    public void Commit_ReplacingWithForce_LeavesNoBackupFiles()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "out.pdf");
        File.WriteAllText(output, "old");

        using (var staging = new StagedOutputFiles(new TemplateFileSystem(), force: true))
        {
            Stage(staging, [output]);
            staging.Commit();
        }

        Assert.Equal("%PDF-NEW", File.ReadAllText(output));
        Assert.Equal([output], Directory.GetFiles(scope.Path));
    }

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "netpdf-virtual");

    private static string V(params string[] parts) => Path.Combine([Root, .. parts]);

    private static void Stage(StagedOutputFiles staging, IEnumerable<string> outputs)
    {
        foreach (var output in outputs)
        {
            using var stream = staging.Create(output);
            stream.Write("%PDF-NEW"u8);
        }
    }
}
