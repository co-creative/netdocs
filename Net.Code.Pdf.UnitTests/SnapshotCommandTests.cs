using System.CommandLine;
using System.Text.Json;
using Net.Code.Pdf.Commands;

namespace Net.Code.Pdf.UnitTests;

/// <summary><c>template snapshot</c> (openspec page-snapshots: comparison, review page, approval; output-safety).</summary>
public sealed class SnapshotCommandTests
{
    // Standard fonts only, so the template can live in a temporary folder; the footer is on every page.
    private const string Template = """
        ---
        theme:
          footerText: "Footer A"
        ---
        # {{ name }}

        :::table rowsFrom=lines
        | Amount |
        |---:|
        | {{ amount }} |
        :::
        """;

    private static string InvoiceTemplate => TemplateRenderingIntegrationTests.ExamplePath("invoices", "templates", "invoice.md");

    private static string InvoiceData => TemplateRenderingIntegrationTests.ExamplePath("invoices", "data", "invoices.batch.json");

    private static (string Template, string Data, string Approved) Write(TempDirectory scope, int lines = 2, string footer = "Footer A")
    {
        var template = Path.Combine(scope.Path, "list.md");
        File.WriteAllText(template, Template.Replace("Footer A", footer, StringComparison.Ordinal));
        var data = Path.Combine(scope.Path, "data.json");
        WriteData(data, lines);
        return (template, data, Path.Combine(scope.Path, "snapshots"));
    }

    private static void WriteData(string path, int lines) =>
        File.WriteAllText(path, JsonSerializer.Serialize(new[]
        {
            new { name = "R1", lines = Enumerable.Range(1, lines).Select(amount => new { amount }).ToArray() },
            new { name = "R2", lines = new[] { new { amount = 1 } } },
        }));

    private static CommandRun Snapshot(string template, string data, string approved, params string[] extra) =>
        Cli.Run(["template", "snapshot", "--template", template, "--data", data, "--approved", approved, "--name", "{name}", .. extra]);

    private static string[] Files(string directory) =>
        Directory.GetFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    [Test]
    public async Task FirstRun_ReportsEveryPageAdded_WritesReceivedPagesAndTheReview_AndReturnsOne()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);

        var run = Snapshot(template, data, approved);

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Error).IsEmpty();
        await Assert.That(run.Output).Contains("added     R1.page-1.svg", StringComparison.Ordinal);
        await Assert.That(run.Output).Contains("2 page(s): 0 unchanged, 0 changed, 2 added, 0 removed.", StringComparison.Ordinal);
        await Assert.That(run.Output).Contains("Review: " + Path.Combine(approved, "review.html"), StringComparison.Ordinal);
        await Assert.That(Files(approved)).IsEquivalentTo(["R1.page-1.received.svg", "R2.page-1.received.svg", "review.html"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Approve_ThenRunAgain_ReturnsZeroAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved);

        var approval = Snapshot(template, data, approved, "--approve");
        await Assert.That(approval.ExitCode).IsEqualTo(0);
        await Assert.That(Files(approved)).IsEquivalentTo(["R1.page-1.svg", "R2.page-1.svg"], CollectionOrdering.Matching);
        var before = Directory.GetFiles(approved).ToDictionary(path => path, File.ReadAllBytes);

        var run = Snapshot(template, data, approved);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output.Trim()).IsEqualTo("2 page(s): 2 unchanged, 0 changed, 0 added, 0 removed.");
        await Assert.That(Directory.GetFiles(approved).Order()).IsEquivalentTo(before.Keys.Order(), CollectionOrdering.Matching);
        foreach (var file in before)
        {
            await Assert.That(File.ReadAllBytes(file.Key)).IsEquivalentTo(file.Value, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Approve_WithoutAnEarlierRun_CreatesTheFolder()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);

        var run = Snapshot(template, data, approved, "--approve");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(Files(approved)).IsEquivalentTo(["R1.page-1.svg", "R2.page-1.svg"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FooterChange_ReportsEveryPageChanged_AndNeverTouchesTheApprovedPages()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved, "--approve");
        var before = Directory.GetFiles(approved).ToDictionary(path => path, File.ReadAllBytes);
        Write(scope, footer: "Footer B");

        var first = Snapshot(template, data, approved);
        var second = Snapshot(template, data, approved);

        await Assert.That(first.ExitCode).IsEqualTo(1);
        await Assert.That(first.Output).Contains("changed   R1.page-1.svg", StringComparison.Ordinal);
        await Assert.That(first.Output).Contains("changed   R2.page-1.svg", StringComparison.Ordinal);
        await Assert.That(second.Output).IsEqualTo(first.Output);
        await Assert.That(Files(approved)).IsEquivalentTo(["R1.page-1.received.svg", "R1.page-1.svg", "R2.page-1.received.svg", "R2.page-1.svg", "review.html"], CollectionOrdering.Matching);
        foreach (var file in before)
        {
            await Assert.That(File.ReadAllBytes(file.Key)).IsEquivalentTo(file.Value, CollectionOrdering.Matching);
        }
        await Assert.That(File.ReadAllText(Path.Combine(approved, "R1.page-1.received.svg"))).Contains("Footer B", StringComparison.Ordinal);
    }

    [Test]
    public async Task ChangeReverted_DeletesTheReceivedPagesAndTheReview()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved, "--approve");
        Write(scope, footer: "Footer B");
        Snapshot(template, data, approved);
        Write(scope);

        var run = Snapshot(template, data, approved);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(Files(approved)).IsEquivalentTo(["R1.page-1.svg", "R2.page-1.svg"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FewerPages_ReportsTheRemovedPage_AndApprovalDeletesIt()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope, lines: 80);
        Snapshot(template, data, approved, "--approve");
        await Assert.That(Files(approved)).Contains("R1.page-2.svg");
        WriteData(data, lines: 2);

        var run = Snapshot(template, data, approved);
        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Output).Contains("removed   R1.page-2.svg", StringComparison.Ordinal);
        await Assert.That(Files(approved)).Contains("R1.page-2.svg");

        var approval = Snapshot(template, data, approved, "--approve");
        await Assert.That(approval.ExitCode).IsEqualTo(0);
        await Assert.That(Files(approved)).IsEquivalentTo(["R1.page-1.svg", "R2.page-1.svg"], CollectionOrdering.Matching);
        await Assert.That(Snapshot(template, data, approved).ExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task RecordThatLeftTheData_IsReportedRemoved_AndApprovalDeletesItsPages()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved, "--approve");
        File.WriteAllText(Path.Combine(approved, "R2.page-1.received.svg"), "left from an earlier run");
        File.WriteAllText(Path.Combine(approved, "README.md"), "not a page");
        File.WriteAllText(data, JsonSerializer.Serialize(new[] { new { name = "R1", lines = new[] { new { amount = 1 } } } }));

        var run = Snapshot(template, data, approved);
        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Output).Contains("removed   R2.page-1.svg", StringComparison.Ordinal);
        await Assert.That(Files(approved)).Contains("R2.page-1.svg");

        await Assert.That(Snapshot(template, data, approved, "--approve").ExitCode).IsEqualTo(0);
        await Assert.That(Files(approved)).IsEquivalentTo(["R1.page-1.svg", "README.md"], CollectionOrdering.Matching);
        await Assert.That(Snapshot(template, data, approved).ExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task ReviewPage_IsOfflineAndShowsTheLayoutEventsOfAChangedPage()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope, lines: 80);
        Snapshot(template, data, approved, "--approve");
        Write(scope, lines: 80, footer: "Footer B");

        Snapshot(template, data, approved);

        var review = File.ReadAllText(Path.Combine(approved, "review.html"));
        await Assert.That(review).DoesNotContain("http:", StringComparison.Ordinal);
        await Assert.That(review).DoesNotContain("https:", StringComparison.Ordinal);
        await Assert.That(review).DoesNotContain("<link", StringComparison.Ordinal);
        await Assert.That(review).Contains("data:image/svg+xml;base64,", StringComparison.Ordinal);
        await Assert.That(review).Contains("mix-blend-mode:difference", StringComparison.Ordinal);
        await Assert.That(review).Contains("HEADER_REPEATED", StringComparison.Ordinal);
        await Assert.That(review).Contains("<span class=\"state changed\">changed</span>", StringComparison.Ordinal);
    }

    [Test]
    public async Task SeveralRecordsWithoutName_AreNamedAfterTheTemplateAndNumbered()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);

        var run = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--approved", approved, "--approve");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(Files(approved)).Contains("list-1.page-1.svg");
        await Assert.That(Files(approved)).Contains("list-2.page-1.svg");
    }

    [Test]
    public async Task OneRecordWithoutName_IsNamedAfterTheTemplate()
    {
        using var scope = new TempDirectory();
        var (template, _, approved) = Write(scope);
        var data = Path.Combine(scope.Path, "one.json");
        File.WriteAllText(data, """[{ "name": "R1", "lines": [] }]""");

        var run = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--approved", approved, "--approve");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(Files(approved)).IsEquivalentTo(["list.page-1.svg"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task InvoiceExample_ApprovedThenUnchanged_ReturnsZero()
    {
        using var scope = new TempDirectory();
        var approved = Path.Combine(scope.Path, "snapshots");

        await Assert.That(Cli.Run("template", "snapshot", "--template", InvoiceTemplate, "--data", InvoiceData, "--approved", approved, "--name", "{invoiceNo}", "--approve").ExitCode).IsEqualTo(0);
        var run = Cli.Run("template", "snapshot", "--template", InvoiceTemplate, "--data", InvoiceData, "--approved", approved, "--name", "{invoiceNo}");

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(run.Output.Trim()).IsEqualTo("2 page(s): 2 unchanged, 0 changed, 0 added, 0 removed.");
    }

    private static class Cli
    {
        public static CommandRun Run(params string[] args)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();

            var exitCode = NetPdfCommandLine.Run(
                args,
                new InvocationConfiguration { Output = output, Error = error },
                new StringReader(string.Empty));

            return new CommandRun(exitCode, output.ToString(), error.ToString());
        }
    }
}
