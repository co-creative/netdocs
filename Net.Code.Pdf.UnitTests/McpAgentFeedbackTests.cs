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

    [Test]
    [Arguments("layout", "index", "Unknown argument 'index'. The tool takes: template,")]
    [Arguments("layout", "recrod", "Did you mean 'record'?")]
    [Arguments("check", "failureOnly", "Did you mean 'failuresOnly'?")]
    [Arguments("snippets", "x", "The tool takes no arguments.")]
    public async Task UnknownArgument_IsRefused(string tool, string argument, string expected)
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, tool, new() { [argument] = 2 });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains(expected, StringComparison.Ordinal);
    }

    [Test]
    public async Task Case_HasTheSameNumberAndNameInCheckAndSnapshot_AlsoAfterAnInvalidCase()
    {
        using var scope = new TempDirectory();
        JsonObject arguments = new() { ["template"] = Template, ["data"] = Data, ["cases"] = true };

        var (check, _) = Call(scope.Path, "check", arguments);
        arguments["approved"] = "approved";
        arguments["statesOnly"] = true;
        var (snapshot, _) = Call(scope.Path, "snapshot", arguments);

        var numbers = check["records"]!.AsArray().ToDictionary(record => record!["case"]!.GetValue<string>(), record => record!["record"]!.GetValue<int>());
        await Assert.That(snapshot["caseErrors"]!.AsArray()).IsNotEmpty();
        await Assert.That(snapshot["caseErrors"]!.AsArray()).All(error => numbers[error!["case"]!.GetValue<string>()] == error["record"]!.GetValue<int>());
        await Assert.That(snapshot["pages"]!.AsArray()).All(page => numbers[page!["case"]!.GetValue<string>()] == page["record"]!.GetValue<int>());
    }

    [Test]
    public async Task Layout_SaysWhichRecordOrCaseItIs()
    {
        using var scope = new TempDirectory();

        var (second, _) = Call(scope.Path, "layout", new() { ["template"] = Template, ["data"] = Data, ["record"] = 2, ["eventsOnly"] = true });
        var (edgeCase, _) = Call(scope.Path, "layout", new() { ["template"] = Template, ["case"] = "long no" });

        await Assert.That(second["record"]!.GetValue<int>()).IsEqualTo(2);
        await Assert.That(second["case"]).IsNull();
        await Assert.That(edgeCase["record"]).IsNull();
        await Assert.That(edgeCase["case"]!.GetValue<string>()).IsEqualTo("long no");
    }

    [Test]
    public async Task CharacterTheFontLacks_NamesTheDataPath_AndTheRecordAsANumber()
    {
        using var scope = new TempDirectory();
        var data = Data.Replace("Bob", "\u0141uk", StringComparison.Ordinal);

        var (json, isError) = Call(scope.Path, "layout", new() { ["template"] = Template, ["data"] = data, ["record"] = 2 });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains("('customer.name') contains 'Ł' (U+0141)", StringComparison.Ordinal);
        await Assert.That(json["record"]!.GetValue<int>()).IsEqualTo(2);
    }

    [Test]
    public async Task Validate_CharacterADeclaredFontLacks_IsInvalidForThatRecord()
    {
        using var scope = new TempDirectory();
        var font = new SyntheticTrueTypeFont();
        foreach (var character in "Quote Q12AnBob 1234567890.,".Distinct().Order())
        {
            font.Map(character);
        }

        await File.WriteAllBytesAsync(Path.Combine(scope.Path, "plain.ttf"), font.Build());
        var template = Template.Replace(
            "checks:", "fonts:\n  Plain:\n    regular: plain.ttf\ntheme:\n  fontName: Plain\n  pageNumberText: \"\"\nchecks:", StringComparison.Ordinal);

        var (valid, _) = Call(scope.Path, "validate", new() { ["template"] = template, ["data"] = Data });
        var (invalid, _) = Call(scope.Path, "validate", new() { ["template"] = template, ["data"] = Data.Replace("Bob", "\u5C71", StringComparison.Ordinal) });

        await Assert.That(valid["valid"]!.GetValue<bool>()).IsTrue().Because(valid.ToJsonString());
        await Assert.That(invalid["valid"]!.GetValue<bool>()).IsFalse();
        await Assert.That(invalid["diagnostics"]!.AsArray().Count).IsEqualTo(1);
        await Assert.That(invalid["diagnostics"]![0]!["message"]!.GetValue<string>()).Contains("(U+5C71) in 'customer.name'", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("{nr}.pdf", "Did you mean '{no}'?")]
    [Arguments("{quoteNumber}.pdf", "The record has: {no}, {customer.name}, {customer.total}.")]
    [Arguments("same.pdf", "for records 1 and 2; use a field in the name pattern that differs per record.")]
    public async Task Render_NamePatternThatFails_SaysWhatToUse(string name, string expected)
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, "render", new() { ["template"] = Template, ["data"] = Data, ["output"] = "out", ["name"] = name }, allowWrite: true);

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains(expected, StringComparison.Ordinal);
    }

    [Test]
    public async Task Review_ExampleInTheDescriptionReads_AndMissingFieldsComeTogether()
    {
        using var scope = new TempDirectory();

        var (example, isError) = Call(scope.Path, "review", new() { ["review"] = JsonNode.Parse(ReviewDocument.Example) });
        var (missing, _) = Call(scope.Path, "review", new() { ["review"] = JsonNode.Parse("""{"reviewVersion":1,"record":1,"comments":[{"page":1,"box":{"x":1}}]}""") });

        await Assert.That(isError).IsFalse().Because(example.ToJsonString());
        await Assert.That(missing["error"]!.GetValue<string>()).IsEqualTo(
            "The review has no 'template', 'sample', 'comments[0].lines', 'comments[0].dataPaths', 'comments[0].text', 'comments[0].box.y', 'comments[0].box.width', 'comments[0].box.height'.");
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
