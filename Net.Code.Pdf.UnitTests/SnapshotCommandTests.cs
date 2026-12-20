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

    [Fact]
    public void FirstRun_ReportsEveryPageAdded_WritesReceivedPagesAndTheReview_AndReturnsOne()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);

        var run = Snapshot(template, data, approved);

        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.Error);
        Assert.Contains("added     R1.page-1.svg", run.Output, StringComparison.Ordinal);
        Assert.Contains("2 page(s): 0 unchanged, 0 changed, 2 added, 0 removed.", run.Output, StringComparison.Ordinal);
        Assert.Contains("Review: " + Path.Combine(approved, "review.html"), run.Output, StringComparison.Ordinal);
        Assert.Equal(["R1.page-1.received.svg", "R2.page-1.received.svg", "review.html"], Files(approved));
    }

    [Fact]
    public void Approve_ThenRunAgain_ReturnsZeroAndWritesNothing()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved);

        var approval = Snapshot(template, data, approved, "--approve");
        Assert.Equal(0, approval.ExitCode);
        Assert.Equal(["R1.page-1.svg", "R2.page-1.svg"], Files(approved));
        var before = Directory.GetFiles(approved).ToDictionary(path => path, File.ReadAllBytes);

        var run = Snapshot(template, data, approved);

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("2 page(s): 2 unchanged, 0 changed, 0 added, 0 removed.", run.Output.Trim());
        Assert.Equal(before.Keys.Order(), Directory.GetFiles(approved).Order());
        Assert.All(before, file => Assert.Equal(file.Value, File.ReadAllBytes(file.Key)));
    }

    [Fact]
    public void Approve_WithoutAnEarlierRun_CreatesTheFolder()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);

        var run = Snapshot(template, data, approved, "--approve");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(["R1.page-1.svg", "R2.page-1.svg"], Files(approved));
    }

    [Fact]
    public void FooterChange_ReportsEveryPageChanged_AndNeverTouchesTheApprovedPages()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved, "--approve");
        var before = Directory.GetFiles(approved).ToDictionary(path => path, File.ReadAllBytes);
        Write(scope, footer: "Footer B");

        var first = Snapshot(template, data, approved);
        var second = Snapshot(template, data, approved);

        Assert.Equal(1, first.ExitCode);
        Assert.Contains("changed   R1.page-1.svg", first.Output, StringComparison.Ordinal);
        Assert.Contains("changed   R2.page-1.svg", first.Output, StringComparison.Ordinal);
        Assert.Equal(first.Output, second.Output);
        Assert.Equal(
            ["R1.page-1.received.svg", "R1.page-1.svg", "R2.page-1.received.svg", "R2.page-1.svg", "review.html"],
            Files(approved));
        Assert.All(before, file => Assert.Equal(file.Value, File.ReadAllBytes(file.Key)));
        Assert.Contains("Footer B", File.ReadAllText(Path.Combine(approved, "R1.page-1.received.svg")), StringComparison.Ordinal);
    }

    [Fact]
    public void ChangeReverted_DeletesTheReceivedPagesAndTheReview()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved, "--approve");
        Write(scope, footer: "Footer B");
        Snapshot(template, data, approved);
        Write(scope);

        var run = Snapshot(template, data, approved);

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(["R1.page-1.svg", "R2.page-1.svg"], Files(approved));
    }

    [Fact]
    public void FewerPages_ReportsTheRemovedPage_AndApprovalDeletesIt()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope, lines: 80);
        Snapshot(template, data, approved, "--approve");
        Assert.Contains("R1.page-2.svg", Files(approved));
        WriteData(data, lines: 2);

        var run = Snapshot(template, data, approved);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("removed   R1.page-2.svg", run.Output, StringComparison.Ordinal);
        Assert.Contains("R1.page-2.svg", Files(approved));

        var approval = Snapshot(template, data, approved, "--approve");
        Assert.Equal(0, approval.ExitCode);
        Assert.Equal(["R1.page-1.svg", "R2.page-1.svg"], Files(approved));
        Assert.Equal(0, Snapshot(template, data, approved).ExitCode);
    }

    [Fact]
    public void RecordThatLeftTheData_IsReportedRemoved_AndApprovalDeletesItsPages()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);
        Snapshot(template, data, approved, "--approve");
        File.WriteAllText(Path.Combine(approved, "R2.page-1.received.svg"), "left from an earlier run");
        File.WriteAllText(Path.Combine(approved, "README.md"), "not a page");
        File.WriteAllText(data, JsonSerializer.Serialize(new[] { new { name = "R1", lines = new[] { new { amount = 1 } } } }));

        var run = Snapshot(template, data, approved);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("removed   R2.page-1.svg", run.Output, StringComparison.Ordinal);
        Assert.Contains("R2.page-1.svg", Files(approved));

        Assert.Equal(0, Snapshot(template, data, approved, "--approve").ExitCode);
        Assert.Equal(["R1.page-1.svg", "README.md"], Files(approved));
        Assert.Equal(0, Snapshot(template, data, approved).ExitCode);
    }

    [Fact]
    public void ReviewPage_IsOfflineAndShowsTheLayoutEventsOfAChangedPage()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope, lines: 80);
        Snapshot(template, data, approved, "--approve");
        Write(scope, lines: 80, footer: "Footer B");

        Snapshot(template, data, approved);

        var review = File.ReadAllText(Path.Combine(approved, "review.html"));
        Assert.DoesNotContain("http:", review, StringComparison.Ordinal);
        Assert.DoesNotContain("https:", review, StringComparison.Ordinal);
        Assert.DoesNotContain("<link", review, StringComparison.Ordinal);
        Assert.Contains("data:image/svg+xml;base64,", review, StringComparison.Ordinal);
        Assert.Contains("mix-blend-mode:difference", review, StringComparison.Ordinal);
        Assert.Contains("HEADER_REPEATED", review, StringComparison.Ordinal);
        Assert.Contains("<span class=\"state changed\">changed</span>", review, StringComparison.Ordinal);
    }

    [Fact]
    public void SeveralRecordsWithoutName_FailsWithExitCodeOne()
    {
        using var scope = new TempDirectory();
        var (template, data, approved) = Write(scope);

        var run = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--approved", approved);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("--name", run.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(approved));
    }

    [Fact]
    public void OneRecordWithoutName_IsNamedAfterTheTemplate()
    {
        using var scope = new TempDirectory();
        var (template, _, approved) = Write(scope);
        var data = Path.Combine(scope.Path, "one.json");
        File.WriteAllText(data, """[{ "name": "R1", "lines": [] }]""");

        var run = Cli.Run("template", "snapshot", "--template", template, "--data", data, "--approved", approved, "--approve");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(["list.page-1.svg"], Files(approved));
    }

    [Fact]
    public void InvoiceExample_ApprovedThenUnchanged_ReturnsZero()
    {
        using var scope = new TempDirectory();
        var approved = Path.Combine(scope.Path, "snapshots");

        Assert.Equal(0, Cli.Run("template", "snapshot", "--template", InvoiceTemplate, "--data", InvoiceData, "--approved", approved, "--name", "{invoiceNo}", "--approve").ExitCode);
        var run = Cli.Run("template", "snapshot", "--template", InvoiceTemplate, "--data", InvoiceData, "--approved", approved, "--name", "{invoiceNo}");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("2 page(s): 2 unchanged, 0 changed, 0 added, 0 removed.", run.Output.Trim());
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
