using System.Text.Json;
using System.Text.Json.Nodes;
using Net.Code.Pdf.Mcp;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// What an agent met when it wrote a template with the MCP tools alone (specs/agent-tools, requirements "Small
/// results", "Record numbers" and "Name patterns"): names, sizes, numbering and messages.
/// </summary>
public sealed class McpAgentFeedbackTests
{
    // One narrow column, so an unbroken name overflows; standard fonts, so non-ASCII text is invalid.
    private const string Template = """
        ---
        data:
          no: string
          customer:
            name: string
            total: number
        checks:
          - name: clean
            noEvents: all
          - pages: { max: 1 }
        ---
        # Quote {{ no }}

        {{ customer.name }} {{ customer.total | number:2 }}

        """;

    private const string Data = """[{"no":"Q1","customer":{"name":"Ann","total":1}},{"no":"Q2","customer":{"name":"Bob","total":2}}]""";

    [Test]
    [Arguments("quote-{no}.pdf")]
    [Arguments("quote-{{ no }}.pdf")]
    [Arguments("quote-{{no}}")]
    public async Task Render_NamePattern_TakesBothFormsOfAField(string name)
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, "render", new() { ["template"] = Template, ["data"] = Data, ["output"] = "out", ["name"] = name }, allowWrite: true);

        await Assert.That(isError).IsFalse().Because(json.ToJsonString());
        await Assert.That(Directory.GetFiles(Path.Combine(scope.Path, "out")).Select(file => Path.GetFileName(file)!).Order()).IsEquivalentTo(["quote-Q1.pdf", "quote-Q2.pdf"]);
    }

    [Test]
    public async Task Render_WithoutNameForSeveralRecords_NamesTheToolsArgument()
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, "render", new() { ["template"] = Template, ["data"] = Data, ["output"] = "out" }, allowWrite: true);

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).IsEqualTo("A name pattern (name) is required when rendering multiple records, such as '{invoiceNo}.pdf'.");
    }

    [Test]
    public async Task Snapshot_WithoutName_NumbersTheRecords_AndStatesOnlyLeavesOutTheSvg()
    {
        using var scope = new TempDirectory();
        JsonObject arguments = new() { ["template"] = Template, ["data"] = Data, ["approved"] = "approved" };

        var (json, isError) = Call(scope.Path, "snapshot", arguments);
        arguments["statesOnly"] = true;
        var (states, _) = Call(scope.Path, "snapshot", arguments);

        await Assert.That(isError).IsFalse().Because(json.ToJsonString());
        await Assert.That(json["pages"]!.AsArray().Select(page => page!["file"]!.GetValue<string>())).IsEquivalentTo(["template-1.page-1.svg", "template-2.page-1.svg"], CollectionOrdering.Matching);
        await Assert.That(json["pages"]!.AsArray().Select(page => page!["record"]!.GetValue<int>())).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(json["pages"]![0]!["received"]!.GetValue<string>()).StartsWith("<svg", StringComparison.Ordinal);
        await Assert.That(states["pages"]![0]!.AsObject().ContainsKey("received")).IsFalse();
        await Assert.That(states["pages"]![0]!["state"]!.GetValue<string>()).IsEqualTo("added");
    }

    [Test]
    public async Task Check_FailuresOnly_KeepsTheFailedChecksAndTheWholeSummary()
    {
        using var scope = new TempDirectory();
        JsonObject arguments = new() { ["template"] = Template, ["data"] = Data, ["cases"] = true };

        var (all, _) = Call(scope.Path, "check", arguments);
        arguments["failuresOnly"] = true;
        var (failures, _) = Call(scope.Path, "check", arguments);

        await Assert.That(JsonNode.DeepEquals(all["summary"], failures["summary"])).IsTrue();
        var failing = all["records"]!.AsArray().Where(record => !record!["passed"]!.GetValue<bool>()).ToList();
        await Assert.That(failing).IsNotEmpty();
        await Assert.That(failures["records"]!.AsArray().Select(record => record!["case"]!.GetValue<string>()))
            .IsEquivalentTo(failing.Select(record => record!["case"]!.GetValue<string>()), CollectionOrdering.Matching);
        var unbroken = failures["records"]!.AsArray().Single(record => record!["case"]!.GetValue<string>() == "unbroken customer.name")!;
        await Assert.That(unbroken["results"]!.AsArray().Select(result => result!["name"]!.GetValue<string>())).IsEquivalentTo(["clean"]);
    }

    [Test]
    public async Task CasesAndLayout_TakeTheNameOfACase()
    {
        using var scope = new TempDirectory();

        var (cases, _) = Call(scope.Path, "cases", new() { ["template"] = Template, ["sample"] = Data, ["case"] = "unbroken customer.name" });
        var (layout, isError) = Call(scope.Path, "layout", new() { ["template"] = Template, ["data"] = Data, ["case"] = "unbroken customer.name", ["eventsOnly"] = true });
        var (unknown, unknownIsError) = Call(scope.Path, "layout", new() { ["template"] = Template, ["case"] = "unbroken customer.nam" });

        await Assert.That(cases.AsArray().Select(record => record!["$case"]!.GetValue<string>())).IsEquivalentTo(["unbroken customer.name"]);
        await Assert.That(cases[0]!["no"]!.GetValue<string>()).IsEqualTo("Q1");
        await Assert.That(isError).IsFalse().Because(layout.ToJsonString());
        await Assert.That(layout["events"]![0]!["type"]!.GetValue<string>()).IsEqualTo("OVERFLOW");
        await Assert.That(unknownIsError).IsTrue();
        await Assert.That(unknown["error"]!.GetValue<string>()).Contains("Did you mean 'unbroken customer.name'?", StringComparison.Ordinal);
    }

    [Test]
    [Arguments(0)]
    [Arguments(3)]
    public async Task Layout_RecordOutsideTheData_CountsFromOne(int record)
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, "layout", new() { ["template"] = Template, ["data"] = Data, ["record"] = record });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).IsEqualTo($"record {record} is outside the data: it has 2 record(s), counted from 1.");
    }

    [Test]
    public async Task Validate_UndeclaredField_IsMarkedWhereItIsWritten_AndListsTheDeclaredOnes()
    {
        using var scope = new TempDirectory();

        var (json, _) = Call(scope.Path, "validate", new() { ["template"] = Template.Replace("{{ customer.total | number:2 }}", "{{ customer.zzz }}", StringComparison.Ordinal) });

        var diagnostic = json["diagnostics"]![0]!;
        await Assert.That(diagnostic["message"]!.GetValue<string>()).Contains("use a declared field: 'customer.name', 'customer.total'.", StringComparison.Ordinal);
        await Assert.That(diagnostic["range"]!["column"]!.GetValue<int>()).IsEqualTo("{{ customer.name }} {{ ".Length + 1);
        await Assert.That(diagnostic["range"]!["endColumn"]!.GetValue<int>()).IsEqualTo("{{ customer.name }} {{ customer.zzz".Length + 1);
    }

    [Test]
    public async Task InlineTemplate_IsNamedWithoutAMadeUpPath()
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, "layout", new() { ["template"] = Template, ["data"] = """[{"no":"Q1","customer":{"total":1}}]""" });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains("(in 'template.md' at line", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("customer.total", "number,currency,percent,default")]
    [Arguments("customer.name", "default")]
    public async Task Complete_Filter_OffersWhatSuitsTheDeclaredType(string path, string expected)
    {
        using var scope = new TempDirectory();
        var text = Template + "{{ " + path + " | ";

        var (json, _) = Call(scope.Path, "complete", new() { ["template"] = text, ["offset"] = text.Length });

        await Assert.That(json["completions"]!.AsArray().Select(item => item!["label"]!.GetValue<string>())).IsEquivalentTo(expected.Split(','), CollectionOrdering.Matching);
    }

    private static (JsonNode Json, bool IsError) Call(string root, string tool, JsonObject arguments, bool allowWrite = false)
    {
        var outcome = new NetPdfTools(new McpRoot(root), allowWrite).Call(
            tool,
            JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments.ToJsonString()),
            CancellationToken.None);
        return (JsonNode.Parse(outcome.Json)!, outcome.IsError);
    }
}
