using System.Text.Json;
using System.Text.Json.Nodes;
using Net.Code.Pdf.Mcp;
using Net.Code.Pdf.Playground;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Requirement "Review tool" (specs/agent-tools): the <c>review</c> tool of <c>netpdf mcp</c>.</summary>
public sealed class McpReviewToolTests
{
    private const string TemplateText = "---\ndata:\n  total: number\n---\n# Quote\n\nTotal: {{ total }}\n";

    // Written by the playground itself, so its writer and this reader can't drift apart.
    private static readonly string ReviewJson = PlaygroundReview.ToReviewJson(
        [
            new PlaygroundComment(2, 56.7, 120.25, 300, 40.5, [7, 80], ["total"], "Too close\nto the \"table\""),
            new PlaygroundComment(1, 0, 0, 10, 10, [], [], "Nothing here"),
        ],
        "template.md",
        sample: null,
        record: 3);

    [Test]
    public async Task Review_FromThePlayground_WithItsTemplate_ReturnsEveryFieldTheIndexAndTheLinesText()
    {
        using var scope = new TempDirectory();
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "review.json"), ReviewJson);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "quote.md"), TemplateText.ReplaceLineEndings("\r\n"));

        var (json, isError) = Call(scope.Path, new JsonObject { ["reviewPath"] = "review.json", ["templatePath"] = "quote.md" });

        await Assert.That(isError).IsFalse().Because(json.ToJsonString());
        var expected = JsonNode.Parse(ReviewJson)!.AsObject();
        expected["index"] = 2;
        expected["comments"]![0]!["source"] = new JsonArray(
            new JsonObject { ["line"] = 7, ["text"] = "Total: {{ total }}" },
            new JsonObject { ["line"] = 80, ["text"] = null });
        expected["comments"]![1]!["source"] = new JsonArray();
        await Assert.That(JsonNode.DeepEquals(json, expected)).IsTrue().Because(json.ToJsonString());
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Review_AsJsonOrText_WithoutATemplate_HasNoSource(bool asText)
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, new JsonObject { ["review"] = asText ? ReviewJson : JsonNode.Parse(ReviewJson) });

        await Assert.That(isError).IsFalse().Because(json.ToJsonString());
        await Assert.That(json["comments"]!.AsArray().Count).IsEqualTo(2);
        await Assert.That(json["comments"]![0]!.AsObject().ContainsKey("source")).IsFalse();
    }

    [Test]
    public async Task Review_TheLineAfterTheFinalLineEnd_IsPastTheEnd()
    {
        using var scope = new TempDirectory();
        var review = JsonNode.Parse(ReviewJson)!;
        review["comments"]![0]!["lines"] = new JsonArray(8);

        var (json, _) = Call(scope.Path, new JsonObject { ["review"] = review, ["template"] = TemplateText });

        await Assert.That(json["comments"]![0]!["source"]![0]!["text"]).IsNull();
    }

    [Test]
    [Arguments("reviewVersion", "2", "reviewVersion")]
    [Arguments("record", "0", "'record'")]
    [Arguments("comments", "{}", "'comments'")]
    [Arguments("comments", """[{"page":1,"box":{"x":0,"y":0,"width":1,"height":1},"lines":[],"dataPaths":[],"text":""},{"box":{}}]""", "'comments[1].page'")]
    [Arguments("comments", """[{"page":1,"box":{"x":0,"y":0,"width":"1","height":1},"lines":[],"dataPaths":[],"text":""}]""", "'comments[0].box.width'")]
    [Arguments("comments", """[{"page":1,"box":{"x":0,"y":0,"width":1,"height":1},"lines":[1,"2"],"dataPaths":[],"text":""}]""", "'comments[0].lines[1]'")]
    public async Task Review_ThatCantBeReadCompletely_IsAnErrorNamingTheField(string field, string value, string named)
    {
        using var scope = new TempDirectory();
        var review = JsonNode.Parse(ReviewJson)!;
        review[field] = JsonNode.Parse(value);

        var (json, isError) = Call(scope.Path, new JsonObject { ["review"] = review });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains(named, StringComparison.Ordinal);
        await Assert.That(json.AsObject().ContainsKey("comments")).IsFalse();
    }

    [Test]
    public async Task Review_WithoutAReview_IsAnError()
    {
        using var scope = new TempDirectory();

        var (json, isError) = Call(scope.Path, []);

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains("'reviewPath'", StringComparison.Ordinal);
    }

    [Test]
    public async Task Review_OutsideTheRoot_IsRefused()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "review.json"), ReviewJson);

        var (json, isError) = Call(root, new JsonObject { ["reviewPath"] = "../review.json" });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains("outside the root", StringComparison.Ordinal);
    }

    private static (JsonNode Json, bool IsError) Call(string root, JsonObject arguments)
    {
        var outcome = new NetPdfTools(new McpRoot(root), allowWrite: false).Call(
            "review",
            JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments.ToJsonString()),
            CancellationToken.None);
        return (JsonNode.Parse(outcome.Json)!, outcome.IsError);
    }
}
