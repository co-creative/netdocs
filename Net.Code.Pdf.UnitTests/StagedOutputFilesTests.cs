using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.UnitTests;

public sealed class StagedOutputFilesTests
{
    [Test]
    public async Task Commit_TargetCreatedAfterStagingWithoutForce_FailsAndKeepsTheTarget()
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

            var exception = Assert.ThrowsExactly<IOException>(staging.Commit);
            await Assert.That(exception.Message).Contains("--force", StringComparison.Ordinal);
        }

        await Assert.That(File.ReadAllText(output)).IsEqualTo("other");
        await Assert.That(Directory.GetFiles(scope.Path)).IsEquivalentTo([output], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Commit_TargetCreatedAfterStagingWithForce_ReplacesTheTarget()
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

        await Assert.That(File.ReadAllText(output)).IsEqualTo("%PDF-NEW");
        await Assert.That(Directory.GetFiles(scope.Path)).IsEquivalentTo([output], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Commit_SecondOfThreeMovesFails_RestoresReplacedOutputsAndLeavesNoTemporaryFiles()
    {
        var memory = new InMemoryTemplateFileSystem(Root);
        string[] outputs = [V("out", "a.pdf"), V("out", "b.pdf"), V("out", "c.pdf")];
        memory.SeedFile(outputs[0], "%PDF-OLD-A"u8.ToArray());
        memory.SeedFile(outputs[1], "%PDF-OLD-B"u8.ToArray());
        var fileSystem = new FailingMoveFileSystem(memory, outputs[1]);

        using (var staging = new StagedOutputFiles(fileSystem, force: true))
        {
            Stage(staging, outputs);

            Assert.ThrowsExactly<IOException>(staging.Commit);
        }

        await Assert.That(memory.ReadFile(outputs[0])).IsEquivalentTo("%PDF-OLD-A"u8.ToArray(), CollectionOrdering.Matching);
        await Assert.That(memory.ReadFile(outputs[1])).IsEquivalentTo("%PDF-OLD-B"u8.ToArray(), CollectionOrdering.Matching);
        await Assert.That(memory.FileExists(outputs[2])).IsFalse();
        await Assert.That(memory.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase)).Order()).IsEquivalentTo([outputs[0], outputs[1]], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Commit_WithDeletions_DeletesTheFilesAndSkipsMissingOnes()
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

        await Assert.That(memory.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase))).IsEquivalentTo([V("out", "new.svg")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Commit_MoveFailsAfterADeletion_RestoresTheDeletedFile()
    {
        var memory = new InMemoryTemplateFileSystem(Root);
        string[] outputs = [V("out", "a.svg"), V("out", "b.svg")];
        memory.SeedFile(V("out", "old.svg"), "old"u8.ToArray());
        var fileSystem = new FailingMoveFileSystem(memory, outputs[1]);

        using (var staging = new StagedOutputFiles(fileSystem, force: true))
        {
            Stage(staging, outputs);
            staging.Delete(V("out", "old.svg"));

            Assert.ThrowsExactly<IOException>(staging.Commit);
        }

        await Assert.That(memory.ReadFile(V("out", "old.svg"))).IsEquivalentTo("old"u8.ToArray(), CollectionOrdering.Matching);
        await Assert.That(memory.Files.Where(f => f.StartsWith(V("out"), StringComparison.OrdinalIgnoreCase))).IsEquivalentTo([V("out", "old.svg")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Commit_MoveFails_RemovesTheDirectoriesItCreated()
    {
        var memory = new InMemoryTemplateFileSystem(Root);
        string[] outputs = [V("new", "sub", "a.pdf"), V("new", "sub", "b.pdf"), V("new", "sub", "c.pdf")];
        var fileSystem = new FailingMoveFileSystem(memory, outputs[1]);

        using (var staging = new StagedOutputFiles(fileSystem, force: false))
        {
            Stage(staging, outputs);

            Assert.ThrowsExactly<IOException>(staging.Commit);
        }

        await Assert.That(memory.Files).DoesNotContain(f => f.StartsWith(V("new"), StringComparison.OrdinalIgnoreCase));
        await Assert.That(memory.DirectoryExists(V("new"))).IsFalse();
        await Assert.That(memory.DirectoryExists(Root)).IsTrue();
    }

    [Test]
    public async Task Dispose_WithoutCommit_RemovesTheDirectoriesItCreatedButKeepsExistingOnes()
    {
        using var scope = new TempDirectory();
        var existing = Path.Combine(scope.Path, "existing");
        Directory.CreateDirectory(existing);

        using (var staging = new StagedOutputFiles(new TemplateFileSystem(), force: false))
        {
            Stage(staging, [Path.Combine(existing, "a.pdf"), Path.Combine(scope.Path, "new", "sub", "b.pdf")]);
        }

        await Assert.That(Directory.Exists(existing)).IsTrue();
        await Assert.That(Directory.GetFiles(existing)).IsEmpty();
        await Assert.That(Directory.Exists(Path.Combine(scope.Path, "new"))).IsFalse();
    }

    [Test]
    public async Task Commit_ReplacingWithForce_LeavesNoBackupFiles()
    {
        using var scope = new TempDirectory();
        var output = Path.Combine(scope.Path, "out.pdf");
        File.WriteAllText(output, "old");

        using (var staging = new StagedOutputFiles(new TemplateFileSystem(), force: true))
        {
            Stage(staging, [output]);
            staging.Commit();
        }

        await Assert.That(File.ReadAllText(output)).IsEqualTo("%PDF-NEW");
        await Assert.That(Directory.GetFiles(scope.Path)).IsEquivalentTo([output], CollectionOrdering.Matching);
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
