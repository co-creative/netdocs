using System.CommandLine;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Net.Code.Pdf.Commands;
using Net.Code.Pdf.Mcp;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The MCP server (openspec/changes/add-agent-tools, requirements "MCP server over stdio", "Tools mirror the library",
/// "Confined file access" and "Resources and authoring prompt"), driven with JSON-RPC over pipes in-process, and once
/// as the built <c>netpdf mcp</c> process.
/// </summary>
public sealed class McpServerTests
{
    private const string Declaration = "---\ndata:\n  total: number\n  customer:\n    name: string\n---\n";

    private static readonly string[] ToolNames =
        ["validate", "explain", "fix", "schema", "cases", "layout", "check", "render", "snapshot", "snippets", "complete", "review"];

    // ---- protocol ----

    [Test]
    public async Task Initialize_ThenToolsList_ListsEveryToolWithAnInputSchema()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var tools = (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().ToList();

        await Assert.That(tools.Select(tool => tool.GetProperty("name").GetString()!)).IsEquivalentTo(ToolNames, CollectionOrdering.Matching);
        foreach (var tool in tools)
        {
            await Assert.That(tool.GetProperty("inputSchema").GetProperty("type").GetString()).IsEqualTo("object");
            await Assert.That(string.IsNullOrWhiteSpace(tool.GetProperty("description").GetString())).IsFalse();
        }
        await Assert.That(client.ServerInfo.GetProperty("name").GetString()).IsEqualTo("netpdf");
    }

    [Test]
    public async Task ToolsCall_ValidateText_WithAMisspelledFilter_ReturnsTheErrorWithItsRangeAndASafeFix()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var (json, isError) = await client.CallAsync("validate", new JsonObject { ["template"] = "Total: {{ total | currncy:EUR }}\n" });

        await Assert.That(isError).IsFalse();
        await Assert.That(json["valid"]!.GetValue<bool>()).IsFalse();
        var diagnostic = (await Assert.That(json["diagnostics"]!.AsArray()).HasSingleItem())!;
        await Assert.That(diagnostic["severity"]!.GetValue<string>()).IsEqualTo("error");
        await Assert.That(diagnostic["range"]!["line"]!.GetValue<int>()).IsEqualTo(1);
        await Assert.That(diagnostic["range"]!["column"]!.GetValue<int>()).IsEqualTo(19);
        var fix = (await Assert.That(diagnostic["fixes"]!.AsArray()).HasSingleItem())!;
        await Assert.That(fix["safe"]!.GetValue<bool>()).IsTrue();
        await Assert.That(fix["edits"]![0]!["newText"]!.GetValue<string>()).IsEqualTo("currency");
    }

    [Test]
    public async Task ToolsCall_PathOutsideTheRoot_FailsStatingSo()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "secret.md"), "# Secret\n");
        await using var client = await McpTestClient.StartAsync(root);

        var (json, isError) = await client.CallAsync("validate", new JsonObject { ["templatePath"] = "../secret.md" });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains("outside the root", StringComparison.Ordinal);
    }

    [Test]
    public async Task ToolsCall_RenderWithoutAllowWrite_FailsStatingWritingIsDisabled_AndWritesNothing()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var (json, isError) = await client.CallAsync("render", new JsonObject
        {
            ["template"] = "# Quote\n",
            ["data"] = new JsonArray(new JsonObject()),
            ["output"] = "quote.pdf",
        });

        await Assert.That(isError).IsTrue();
        await Assert.That(json["error"]!.GetValue<string>()).Contains("Writing is disabled", StringComparison.Ordinal);
        await Assert.That(Directory.EnumerateFileSystemEntries(scope.Path)).IsEmpty();
    }

    [Test]
    public async Task ToolsCall_UnknownTool_IsAProtocolError()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var error = await client.RequestErrorAsync("tools/call", new JsonObject { ["name"] = "approve", ["arguments"] = new JsonObject() });

        await Assert.That(error.GetProperty("message").GetString()).Contains("Unknown tool 'approve'", StringComparison.Ordinal);
    }

    [Test]
    public async Task PromptsList_ListsAuthorTemplate_WhoseTextNamesTheToolsInTheOrderOfTheLoop()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var prompts = (await client.RequestAsync("prompts/list")).GetProperty("prompts").EnumerateArray().ToList();
        await Assert.That((await Assert.That(prompts).HasSingleItem()).GetProperty("name").GetString()).IsEqualTo("author-template");

        var prompt = await client.RequestAsync("prompts/get", new JsonObject { ["name"] = "author-template" });
        var text = prompt.GetProperty("messages")[0].GetProperty("content").GetProperty("text").GetString()!;
        var positions = new[] { "`schema`", "`validate`", "`fix`", "`check`", "`snapshot`" }
            .Select(tool => text.IndexOf(tool, StringComparison.Ordinal))
            .ToList();
        foreach (var position in positions)
        {
            await Assert.That(position >= 0).IsTrue().Because(text);
        }
        await Assert.That(positions).IsEquivalentTo(positions.Order(), CollectionOrdering.Matching);
        await Assert.That(text).Contains("cases: true", StringComparison.Ordinal);
        await Assert.That(text).Contains("--approve", StringComparison.Ordinal);
        await Assert.That(text).Contains("`review`", StringComparison.Ordinal);
    }

    [Test]
    public async Task Resources_ListTheFormatChecksAndLayoutReport_ReadFromTheDocs()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var uris = (await client.RequestAsync("resources/list")).GetProperty("resources").EnumerateArray()
            .Select(resource => resource.GetProperty("uri").GetString())
            .ToList();
        await Assert.That(uris).IsEquivalentTo(new string?[] { "netpdf://docs/template-format", "netpdf://docs/checks", "netpdf://docs/layout-report", "netpdf://docs/author-template" }, CollectionOrdering.Matching);

        async Task<string> Read(string uri) => (await client.RequestAsync("resources/read", new JsonObject { ["uri"] = uri }))
            .GetProperty("contents")[0].GetProperty("text").GetString()!;
        var docs = Path.Combine(RepositoryRoot(), "docs", "templating");
        await Assert.That((await Read("netpdf://docs/template-format")).ReplaceLineEndings("\n")).IsEqualTo(File.ReadAllText(Path.Combine(docs, "template-format.md")).ReplaceLineEndings("\n"));
        var checks = await Read("netpdf://docs/checks");
        await Assert.That(checks).StartsWith("## Checks\n", StringComparison.Ordinal);
        await Assert.That(checks).Contains("checks:", StringComparison.Ordinal);
        await Assert.That(checks).DoesNotContain("\n## ", StringComparison.Ordinal);
        await Assert.That(await Read("netpdf://docs/layout-report")).StartsWith("# ", StringComparison.Ordinal);
        await Assert.That(await Read("netpdf://docs/author-template")).IsEqualTo(NetPdfDocs.AuthorTemplatePrompt());
    }

    // ---- confinement ----

    [Test]
    public async Task Root_Resolve_RefusesDotDotEscapesAndAbsolutePathsOutside_AndAcceptsPathsInside()
    {
        using var scope = new TempDirectory();
        var root = new McpRoot(Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName);

        await Assert.That(root.Resolve(Path.Combine("a", "..", "a", "b.md"), "templatePath")).IsEqualTo(Path.Combine(root.FullPath, "a", "b.md"));
        Assert.ThrowsExactly<McpPathException>(() => root.Resolve(Path.Combine("..", "..", "secrets", "template.md"), "templatePath"));
        Assert.ThrowsExactly<McpPathException>(() => root.Resolve(Path.Combine(scope.Path, "other.md"), "templatePath"));
        Assert.ThrowsExactly<McpPathException>(() => root.Resolve(Path.Combine(scope.Path, "root-sibling", "x.md"), "templatePath"));
    }

    [Test]
    public async Task Root_Resolve_RefusesASymbolicLinkPointingOutside()
    {
        using var scope = new TempDirectory();
        var outside = Directory.CreateDirectory(Path.Combine(scope.Path, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "secret.md"), "# Secret\n");
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(rootPath, "link"), outside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // Creating symbolic links needs a privilege on Windows.
        }

        var root = new McpRoot(rootPath);
        var tools = new NetPdfTools(root, allowWrite: false);

        Assert.ThrowsExactly<McpPathException>(() => root.Resolve(Path.Combine("link", "secret.md"), "templatePath"));
        var outcome = tools.Call("validate", Arguments(new JsonObject { ["templatePath"] = "link/secret.md" }), CancellationToken.None);
        await Assert.That(outcome.IsError).IsTrue();
        await Assert.That(outcome.Json).Contains("outside the root", StringComparison.Ordinal);
    }

    [Test]
    public async Task ConfinedFileSystem_ReadOnly_RefusesEveryWrite_AndHidesFilesOutsideTheRoot()
    {
        using var scope = new TempDirectory();
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "outside.txt"), "x");
        var fileSystem = new ConfinedFileSystem(new McpRoot(rootPath), allowWrite: false);

        await Assert.That(fileSystem.FileExists(Path.Combine("..", "outside.txt"))).IsFalse();
        Assert.ThrowsExactly<McpPathException>(() => fileSystem.OpenRead(Path.Combine("..", "outside.txt")));
        Assert.ThrowsExactly<UnauthorizedAccessException>(() => fileSystem.OpenWrite("new.txt"));
        Assert.ThrowsExactly<UnauthorizedAccessException>(() => fileSystem.CreateDirectory("folder"));
        Assert.ThrowsExactly<UnauthorizedAccessException>(() => fileSystem.DeleteFile("new.txt"));
        await Assert.That(Directory.EnumerateFileSystemEntries(rootPath)).IsEmpty();
    }

    [Test]
    public async Task Assets_OutsideTheRoot_AreRefused()
    {
        using var scope = new TempDirectory();
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        var tools = new NetPdfTools(new McpRoot(rootPath), allowWrite: false);

        var outcome = tools.Call("validate", Arguments(new JsonObject { ["template"] = "# Quote\n", ["assets"] = ".." }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsTrue();
        await Assert.That(outcome.Json).Contains("outside the root", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("relative image")]
    [Arguments("absolute image")]
    [Arguments("image from the data")]
    [Arguments("font")]
    public async Task TemplateAssets_OutsideTheRoot_AreRefused(string kind)
    {
        using var scope = new TempDirectory();
        var outside = Directory.CreateDirectory(Path.Combine(scope.Path, "outside")).FullName;
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        var logo = Path.Combine(RepositoryRoot(), "example", "invoices", "assets", "logo.png");
        File.Copy(logo, Path.Combine(outside, "logo.png"));
        File.Copy(logo, Path.Combine(rootPath, "logo.png"));
        File.Copy(Path.Combine(RepositoryRoot(), "example", "fonts", "Lato-Regular.ttf"), Path.Combine(outside, "font.ttf"));
        var tools = new NetPdfTools(new McpRoot(rootPath), allowWrite: false);
        var absolute = Path.Combine(outside, "logo.png").Replace('\\', '/');
        var (template, record) = kind switch
        {
            "relative image" => ("![](../outside/logo.png)\n", new JsonObject()),
            "absolute image" => ($"![]({absolute})\n", new JsonObject()),
            "image from the data" => ("---\ndata:\n  logo: string\n---\n![]({{ logo }})\n", new JsonObject { ["logo"] = "../outside/logo.png" }),
            _ => ("---\nfonts:\n  Outside:\n    regular: ../outside/font.ttf\ntheme:\n  fontName: \"Outside\"\n---\n# Hi\n", new JsonObject()),
        };
        JsonObject Layout(string text, JsonObject data) => new() { ["template"] = text, ["data"] = new JsonArray(data) };

        var outcome = tools.Call("layout", Arguments(Layout(template, record)), CancellationToken.None);
        var inside = tools.Call("layout", Arguments(Layout("![](logo.png)\n", new JsonObject())), CancellationToken.None);

        await Assert.That(outcome.IsError).IsTrue().Because(outcome.Json);
        await Assert.That(inside.IsError).IsFalse().Because(inside.Json);
    }

    [Test]
    public async Task Render_WithAllowWrite_WritesThePdf_AndOverwritesOnlyWithForce()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: true);
        JsonObject Render(bool force) => new()
        {
            ["template"] = "# Quote {{ number }}\n",
            ["data"] = new JsonArray(new JsonObject { ["number"] = "Q-1" }),
            ["output"] = "out/quote.pdf",
            ["force"] = force,
        };

        var first = tools.Call("render", Arguments(Render(force: false)), CancellationToken.None);
        await Assert.That(first.IsError).IsFalse().Because(first.Json);
        var pdf = Path.Combine(scope.Path, "out", "quote.pdf");
        await Assert.That(File.Exists(pdf)).IsTrue();
        await Assert.That(JsonNode.Parse(first.Json)!["files"]![0]!.GetValue<string>()).Contains("quote.pdf", StringComparison.Ordinal);

        var again = tools.Call("render", Arguments(Render(force: false)), CancellationToken.None);
        await Assert.That(again.IsError).IsTrue();
        await Assert.That(again.Json).Contains("already exists", StringComparison.Ordinal);
        await Assert.That(again.Json).Contains("force: true", StringComparison.Ordinal);

        await Assert.That(tools.Call("render", Arguments(Render(force: true)), CancellationToken.None).IsError).IsFalse();
    }

    [Test]
    public async Task Render_OutputOutsideTheRoot_IsRefused()
    {
        using var scope = new TempDirectory();
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        var tools = new NetPdfTools(new McpRoot(rootPath), allowWrite: true);

        var outcome = tools.Call("render", Arguments(new JsonObject
        {
            ["template"] = "# Quote\n",
            ["data"] = new JsonArray(new JsonObject()),
            ["output"] = "../quote.pdf",
        }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsTrue();
        await Assert.That(outcome.Json).Contains("outside the root", StringComparison.Ordinal);
        await Assert.That(File.Exists(Path.Combine(scope.Path, "quote.pdf"))).IsFalse();
    }

    // ---- tools ----

    [Test]
    public async Task Snapshot_ComparesInMemory_ReturnsStatesAndReceivedSvgs_AndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "quote.md");
        var data = Path.Combine(scope.Path, "quote.json");
        File.WriteAllText(template, "# Quote {{ number }}\n");
        File.WriteAllText(data, """[{ "number": "Q-1" }]""");
        var approved = Path.Combine(scope.Path, "approved");
        await Assert.That(RunCli("template", "snapshot", "--template", template, "--data", data, "--approved", approved, "--approve").ExitCode).IsEqualTo(0);
        File.WriteAllText(template, "# Offer {{ number }}\n");
        var before = Listing(scope.Path);
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: true);

        var outcome = tools.Call("snapshot", Arguments(new JsonObject
        {
            ["templatePath"] = "quote.md",
            ["dataPath"] = "quote.json",
            ["approved"] = "approved",
        }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        var page = (await Assert.That(json["pages"]!.AsArray()).HasSingleItem())!;
        await Assert.That(page["state"]!.GetValue<string>()).IsEqualTo("changed");
        await Assert.That(page["file"]!.GetValue<string>()).IsEqualTo("quote.page-1.svg");
        await Assert.That(page["received"]!.GetValue<string>().TrimStart()).StartsWith("<svg", StringComparison.Ordinal);
        await Assert.That(json["summary"]!["changed"]!.GetValue<int>()).IsEqualTo(1);
        await Assert.That(Listing(scope.Path)).IsEqualTo(before);
    }

    [Test]
    public async Task Fix_ReturnsTheFixedText_AndLeavesTheFileAlone()
    {
        using var scope = new TempDirectory();
        var path = Path.Combine(scope.Path, "quote.md");
        var original = Declaration + "Dear {{ customer.nmae }}, total {{ total | currncy:EUR }}\n";
        File.WriteAllText(path, original);
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: true);

        var outcome = tools.Call("fix", Arguments(new JsonObject { ["templatePath"] = "quote.md" }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        await Assert.That(json["changed"]!.GetValue<bool>()).IsTrue();
        await Assert.That(json["valid"]!.GetValue<bool>()).IsTrue();
        await Assert.That(json["text"]!.GetValue<string>()).Contains("{{ customer.name }}", StringComparison.Ordinal);
        await Assert.That(json["text"]!.GetValue<string>()).Contains("currency:EUR", StringComparison.Ordinal);
        await Assert.That(json["applied"]!.AsArray().Count).IsEqualTo(2);
        await Assert.That(File.ReadAllText(path)).IsEqualTo(original);
    }

    [Test]
    public async Task TemplateError_IsAToolResultWithTheDiagnostics()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("schema", Arguments(new JsonObject { ["template"] = "Total: {{ total | currncy:EUR }}\n" }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsTrue();
        var json = JsonNode.Parse(outcome.Json)!;
        await Assert.That(string.IsNullOrWhiteSpace(json["error"]!.GetValue<string>())).IsFalse();
        var diagnostic = (await Assert.That(json["diagnostics"]!.AsArray()).HasSingleItem())!;
        await Assert.That(diagnostic["fixes"]![0]!["edits"]![0]!["newText"]!.GetValue<string>()).IsEqualTo("currency");
    }

    [Test]
    public async Task MissingTemplate_AndWrongArgumentTypes_AreToolErrors()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var missing = tools.Call("validate", Arguments([]), CancellationToken.None);
        var wrongType = tools.Call("schema", Arguments(new JsonObject { ["template"] = "# Q\n", ["record"] = "yes" }), CancellationToken.None);

        await Assert.That(missing.IsError).IsTrue();
        await Assert.That(missing.Json).Contains("templatePath", StringComparison.Ordinal);
        await Assert.That(wrongType.IsError).IsTrue();
        await Assert.That(wrongType.Json).Contains("'record' must be true or false", StringComparison.Ordinal);
    }

    [Test]
    public async Task Explain_ReturnsTheOutline()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("explain", Arguments(new JsonObject { ["template"] = "# Quote\n\nTotal due\n---\n" }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        await Assert.That(json["template"]!.GetValue<string>()).IsEqualTo("template.md");
        await Assert.That(json["outline"]!.AsArray()).IsNotEmpty();
        await Assert.That(json["warnings"]!.AsArray()).Contains(warning => warning!["code"]!.GetValue<string>() == "SETEXT_HEADING");
    }

    [Test]
    public async Task Explain_TemplateTextWithABrand_ResolvesItInTheRoot_AndListsTheEffectiveLook()
    {
        using var scope = new TempDirectory();
        File.WriteAllText(Path.Combine(scope.Path, "acme.yml"), "theme:\n  accentColor: \"#C8102E\"\n");
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("explain", Arguments(new JsonObject { ["template"] = "---\nbrand: acme.yml\n---\n# Quote\n" }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        await Assert.That(json["brand"]!.GetValue<string>()).IsEqualTo("acme.yml");
        await Assert.That(json["effective"]!.AsArray()).Contains(value =>
            value!["key"]!.GetValue<string>() == "theme.accentColor" &&
            value["value"]!.GetValue<string>() == "#C8102E" &&
            value["source"]!.GetValue<string>() == "brand acme.yml");
    }

    [Test]
    public async Task Validate_BrandOutsideTheRoot_IsNotRead()
    {
        using var scope = new TempDirectory();
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "acme.yml"), "theme:\n  fontSize: 10\n");
        var tools = new NetPdfTools(new McpRoot(rootPath), allowWrite: false);

        var outcome = tools.Call("validate", Arguments(new JsonObject { ["template"] = "---\nbrand: ../acme.yml\n---\n# Quote\n" }), CancellationToken.None);

        await Assert.That(outcome.Json).Contains("'../acme.yml'", StringComparison.Ordinal);
        await Assert.That(outcome.Json).Contains("\"valid\": false", StringComparison.Ordinal);
    }

    [Test]
    public async Task Complete_AtAFilterPosition_OffersTheFilters_AndSnippetsListsTheCatalogue()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("complete", Arguments(new JsonObject { ["template"] = "Total: {{ total | }}\n", ["line"] = 1, ["column"] = 19 }), CancellationToken.None);
        var snippets = tools.Call("snippets", Arguments([]), CancellationToken.None);

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        var labels = JsonNode.Parse(outcome.Json)!["completions"]!.AsArray().Select(item => item!["label"]!.GetValue<string>()).ToList();
        await Assert.That(labels).Contains("currency");
        await Assert.That(JsonNode.Parse(outcome.Json)!["offset"]!.GetValue<int>()).IsEqualTo(18);
        await Assert.That(JsonNode.Parse(snippets.Json)!["snippets"]!.AsArray()).IsNotEmpty();
    }

    [Test]
    public async Task Complete_TakesSampleDataFromDataPath()
    {
        using var scope = new TempDirectory();
        File.WriteAllText(Path.Combine(scope.Path, "sample.json"), """[{ "customer": { "name": "Ada" } }]""");
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("complete", Arguments(new JsonObject { ["template"] = "Dear {{ cus\n", ["line"] = 1, ["column"] = 12, ["dataPath"] = "sample.json" }), CancellationToken.None);
        var outside = tools.Call("complete", Arguments(new JsonObject { ["template"] = "{{ \n", ["offset"] = 3, ["dataPath"] = "../sample.json" }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        await Assert.That(JsonNode.Parse(outcome.Json)!["completions"]!.AsArray()).Contains(item => item!["label"]!.GetValue<string>().StartsWith("customer", StringComparison.Ordinal));
        await Assert.That(outside.IsError).IsTrue();
        await Assert.That(outside.Json).Contains("outside the root", StringComparison.Ordinal);
    }

    [Test]
    public async Task Complete_InABrandFile_OffersTheLookKeysOnly()
    {
        using var scope = new TempDirectory();
        File.WriteAllText(Path.Combine(scope.Path, "brand.yml"), "");
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("complete", Arguments(new JsonObject { ["templatePath"] = "brand.yml", ["offset"] = 0 }), CancellationToken.None);
        var withData = tools.Call("complete", Arguments(new JsonObject { ["templatePath"] = "brand.yml", ["offset"] = 0, ["data"] = "[]" }), CancellationToken.None);

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        var labels = JsonNode.Parse(outcome.Json)!["completions"]!.AsArray().Select(item => item!["label"]!.GetValue<string>()).ToList();
        await Assert.That(labels).Contains("theme");
        await Assert.That(labels).Contains("locked");
        await Assert.That(labels).DoesNotContain("data");
        await Assert.That(labels).DoesNotContain("checks");
        await Assert.That(withData.IsError).IsTrue();
    }

    // ---- contract: the same JSON as the CLI ----

    [Test]
    public async Task Validate_EqualsTheCliJson()
    {
        var (tools, template, data) = InvoiceExample();

        var outcome = tools.Call("validate", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json" }), CancellationToken.None);
        var cli = RunCli("template", "validate", "--template", template, "--data", data, "--format", "json");

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        await Assert.That(outcome.Json).IsEqualTo(cli.Output);
    }

    [Test]
    public async Task CheckCases_EqualsTheCliJson()
    {
        var (tools, template, _) = InvoiceExample();

        var outcome = tools.Call("check", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["cases"] = true }), CancellationToken.None);
        var cli = RunCli("template", "check", "--template", template, "--cases", "--format", "json");

        await Assert.That(outcome.IsError).IsFalse().Because(outcome.Json);
        await Assert.That(outcome.Json).IsEqualTo(cli.Output);
        await Assert.That(JsonNode.Parse(outcome.Json)!["records"]!.AsArray()).IsNotEmpty();
    }

    [Test]
    public async Task Layout_EqualsTheCliJson_AndFiltersPagesAndEvents()
    {
        var (tools, template, data) = InvoiceExample();

        var outcome = tools.Call("layout", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json", ["record"] = 2 }), CancellationToken.None);
        var cli = RunCli("template", "layout", "--template", template, "--data", data, "--record", "2");
        var eventsOnly = tools.Call("layout", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json", ["eventsOnly"] = true }), CancellationToken.None);
        var noPages = tools.Call("layout", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json", ["pages"] = new JsonArray(99) }), CancellationToken.None);

        // The CLI's report, with the number of the record that was asked for.
        var expected = JsonNode.Parse(cli.Output)!;
        expected["record"] = 2;
        expected["case"] = null;
        await Assert.That(JsonNode.DeepEquals(JsonNode.Parse(outcome.Json), expected)).IsTrue();
        Assert.Null(JsonNode.Parse(eventsOnly.Json)!["pages"]);
        Assert.NotNull(JsonNode.Parse(eventsOnly.Json)!["events"]);
        await Assert.That(JsonNode.Parse(noPages.Json)!["pages"]!.AsArray()).IsEmpty();
        await Assert.That(JsonNode.Parse(noPages.Json)!["events"]!.AsArray()).IsEmpty();
    }

    [Test]
    public async Task SchemaAndCases_EqualTheCliOutput()
    {
        var (tools, template, data) = InvoiceExample();
        using var scope = new TempDirectory();
        var casesFile = Path.Combine(scope.Path, "cases.json");

        var schema = tools.Call("schema", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md" }), CancellationToken.None);
        var cases = tools.Call("cases", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["samplePath"] = "data/invoices.single.json", ["many"] = 5 }), CancellationToken.None);
        var cliSchema = RunCli("template", "schema", "--template", template);
        await Assert.That(RunCli("template", "cases", "--template", template, "--sample", Path.Combine(Path.GetDirectoryName(data)!, "invoices.single.json"), "--many", "5", "--output", casesFile).ExitCode).IsEqualTo(0);

        await Assert.That(schema.Json).IsEqualTo(cliSchema.Output);
        await Assert.That(cases.Json).IsEqualTo(File.ReadAllText(casesFile));
    }

    // ---- the process ----

    [Test]
    public async Task Process_ReadsAndWritesUtf8_WhenItsStreamsAreRedirected()
    {
        var dll = Path.Combine(RepositoryRoot(), "Net.Code.Pdf", "bin", Configuration(), "net11.0", "netpdf.dll");
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "euro.md");
        await File.WriteAllTextAsync(template, "- {{ price }} \u2013 caf\u00e9\n", TestContext.Current!.Execution.CancellationToken);
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false, throwOnInvalidBytes: true),
            StandardErrorEncoding = new UTF8Encoding(false, throwOnInvalidBytes: true),
        };
        foreach (var argument in new[] { dll, "template", "layout", "--template", template, "--data", "-" })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current!.Execution.CancellationToken);
        await process.StandardInput.WriteAsync("[{\"price\":\"\u20ac 5\"}]");
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current!.Execution.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current!.Execution.CancellationToken);

        await Assert.That(await stderr).IsEmpty();
        using var report = JsonDocument.Parse(output);
        await Assert.That(output).Contains("\u20ac 5 \u2013 caf\u00e9", StringComparison.Ordinal);
        await Assert.That(output).Contains("\u2022", StringComparison.Ordinal);
    }

    [Test]
    public async Task Process_NetpdfMcp_AnswersEveryLineOnStdout_AndLogsOnStderr()
    {
        var dll = Path.Combine(RepositoryRoot(), "Net.Code.Pdf", "bin", Configuration(), "net11.0", "netpdf.dll");
        await Assert.That(File.Exists(dll)).IsTrue().Because($"Build the CLI first: {dll}");
        using var scope = new TempDirectory();
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in new[] { dll, "mcp", "--root", scope.Path })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current!.Execution.CancellationToken);
        string[] requests =
        [
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"validate","arguments":{"template":"Total: {{ total | currncy:EUR }}\n"}}}""",
            """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"validate","arguments":{"templatePath":"../../secrets/template.md"}}}""",
            """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"render","arguments":{"template":"# Q\n","data":[{}],"output":"q.pdf"}}}""",
        ];
        foreach (var request in requests)
        {
            await process.StandardInput.WriteLineAsync(request);
        }

        process.StandardInput.Close();
        var lines = new List<string>();
        while (await process.StandardOutput.ReadLineAsync(TestContext.Current!.Execution.CancellationToken) is { } line)
        {
            lines.Add(line);
        }

        await process.WaitForExitAsync(TestContext.Current!.Execution.CancellationToken);

        await Assert.That(process.ExitCode).IsEqualTo(0);
        var responses = lines.Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToDictionary(response => response.GetProperty("id").GetInt32());
        await Assert.That(responses.Keys.Order()).IsEquivalentTo([1, 2, 3, 4, 5], CollectionOrdering.Matching);
        await Assert.That(responses[2].GetProperty("result").GetProperty("tools").GetArrayLength()).IsEqualTo(ToolNames.Length);
        await Assert.That(responses[3].GetProperty("result").GetProperty("isError").GetBoolean()).IsFalse();
        await Assert.That(responses[3].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()).Contains("currency", StringComparison.Ordinal);
        await Assert.That(responses[4].GetProperty("result").GetProperty("isError").GetBoolean()).IsTrue();
        await Assert.That(responses[4].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()).Contains("outside the root", StringComparison.Ordinal);
        await Assert.That(responses[5].GetProperty("result").GetProperty("isError").GetBoolean()).IsTrue();
        await Assert.That(responses[5].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()).Contains("Writing is disabled", StringComparison.Ordinal);
        await Assert.That(await stderr).Contains("read-only", StringComparison.Ordinal);
        await Assert.That(Directory.EnumerateFileSystemEntries(scope.Path)).IsEmpty();
    }

    [Test]
    public async Task Command_RootThatIsNotADirectory_FailsWithExitCodeOne()
    {
        using var scope = new TempDirectory();
        var error = new StringWriter();

        var exitCode = await new McpCommand(error).RunAsync(Path.Combine(scope.Path, "missing"), allowWrite: false, TestContext.Current!.Execution.CancellationToken);

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(error.ToString()).Contains("--root", StringComparison.Ordinal);
    }

    // ---- helpers ----

    private static IDictionary<string, JsonElement> Arguments(JsonObject arguments) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments.ToJsonString())!;

    // The invoice example as the root (read-only), and its template and batch data as full paths for the CLI.
    private static (NetPdfTools Tools, string Template, string Data) InvoiceExample()
    {
        var root = Path.Combine(RepositoryRoot(), "example", "invoices");
        return (
            new NetPdfTools(new McpRoot(root), allowWrite: false),
            Path.Combine(root, "templates", "invoice.md"),
            Path.Combine(root, "data", "invoices.batch.json"));
    }

    private static (int ExitCode, string Output, string Error) RunCli(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = NetPdfCommandLine.Run(args, new InvocationConfiguration { Output = output, Error = error });
        return (exitCode, output.ToString(), error.ToString());
    }

    // Every file under the folder with its bytes, to show nothing was written.
    private static string Listing(string folder) =>
        string.Join("\n", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => $"{Path.GetRelativePath(folder, file)} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))}"));

    private static string Configuration() =>
        new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent!.Name;

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Net.Code.Pdf.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (Net.Code.Pdf.slnx) not found.");
    }

    /// <summary>An MCP client over pipes to <see cref="NetPdfMcpServer"/> running in-process, initialized.</summary>
    private sealed class McpTestClient : IAsyncDisposable
    {
        private readonly Pipe _toServer = new();
        private readonly Pipe _fromServer = new();
        private readonly StreamReader _reader;
        private readonly Stream _writer;
        private readonly Task _server;
        private int _nextId;

        private McpTestClient(string root, bool allowWrite)
        {
            _reader = new StreamReader(_fromServer.Reader.AsStream());
            _writer = _toServer.Writer.AsStream();
            _server = NetPdfMcpServer.RunAsync(
                _toServer.Reader.AsStream(),
                _fromServer.Writer.AsStream(),
                TextWriter.Null,
                new McpRoot(root),
                allowWrite,
                CancellationToken.None);
        }

        public JsonElement ServerInfo { get; private set; }

        public static async Task<McpTestClient> StartAsync(string root, bool allowWrite = false)
        {
            var client = new McpTestClient(root, allowWrite);
            var result = await client.RequestAsync("initialize", new JsonObject
            {
                ["protocolVersion"] = "2025-06-18",
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "test", ["version"] = "1" },
            });
            client.ServerInfo = result.GetProperty("serverInfo").Clone();
            await client.SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
            return client;
        }

        public async Task<(JsonNode Json, bool IsError)> CallAsync(string tool, JsonObject arguments)
        {
            var result = await RequestAsync("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments });
            var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
            return (JsonNode.Parse(text)!, result.TryGetProperty("isError", out var isError) && isError.GetBoolean());
        }

        public async Task<JsonElement> RequestAsync(string method, JsonObject? parameters = null)
        {
            var response = await ExchangeAsync(method, parameters);
            await Assert.That(response.TryGetProperty("result", out var result)).IsTrue().Because(response.ToString());
            return result.Clone();
        }

        public async Task<JsonElement> RequestErrorAsync(string method, JsonObject? parameters = null)
        {
            var response = await ExchangeAsync(method, parameters);
            await Assert.That(response.TryGetProperty("error", out var error)).IsTrue().Because(response.ToString());
            return error.Clone();
        }

        public async ValueTask DisposeAsync()
        {
            await _toServer.Writer.CompleteAsync();
            await _server.WaitAsync(TimeSpan.FromSeconds(30));
            _reader.Dispose();
        }

        private async Task<JsonElement> ExchangeAsync(string method, JsonObject? parameters)
        {
            var id = Interlocked.Increment(ref _nextId);
            var request = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
            if (parameters is not null)
            {
                request["params"] = parameters;
            }

            await SendAsync(request);
            var cancellationToken = TestContext.Current!.Execution.CancellationToken;
            while (await _reader.ReadLineAsync(cancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(60), cancellationToken) is { } line)
            {
                var message = JsonDocument.Parse(line).RootElement;
                if (message.TryGetProperty("id", out var responseId) && responseId.ValueKind == JsonValueKind.Number && responseId.GetInt32() == id)
                {
                    return message.Clone();
                }
            }

            throw new InvalidOperationException("The server closed its output.");
        }

        private async Task SendAsync(JsonObject message)
        {
            await _writer.WriteAsync(Encoding.UTF8.GetBytes(message.ToJsonString() + "\n"));
            await _writer.FlushAsync();
        }
    }
}
