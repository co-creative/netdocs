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
        ["validate", "explain", "fix", "schema", "cases", "layout", "check", "render", "snapshot", "snippets", "complete"];

    // ---- protocol ----

    [Fact]
    public async Task Initialize_ThenToolsList_ListsEveryToolWithAnInputSchema()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var tools = (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().ToList();

        Assert.Equal(ToolNames, tools.Select(tool => tool.GetProperty("name").GetString()));
        Assert.All(tools, tool =>
        {
            Assert.Equal("object", tool.GetProperty("inputSchema").GetProperty("type").GetString());
            Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("description").GetString()));
        });
        Assert.Equal("netpdf", client.ServerInfo.GetProperty("name").GetString());
    }

    [Fact]
    public async Task ToolsCall_ValidateText_WithAMisspelledFilter_ReturnsTheErrorWithItsRangeAndASafeFix()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var (json, isError) = await client.CallAsync("validate", new JsonObject { ["template"] = "Total: {{ total | currncy:EUR }}\n" });

        Assert.False(isError);
        Assert.False(json["valid"]!.GetValue<bool>());
        var diagnostic = Assert.Single(json["diagnostics"]!.AsArray())!;
        Assert.Equal("error", diagnostic["severity"]!.GetValue<string>());
        Assert.Equal(1, diagnostic["range"]!["line"]!.GetValue<int>());
        Assert.Equal(19, diagnostic["range"]!["column"]!.GetValue<int>());
        var fix = Assert.Single(diagnostic["fixes"]!.AsArray())!;
        Assert.True(fix["safe"]!.GetValue<bool>());
        Assert.Equal("currency", fix["edits"]![0]!["newText"]!.GetValue<string>());
    }

    [Fact]
    public async Task ToolsCall_PathOutsideTheRoot_FailsStatingSo()
    {
        using var scope = new TempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "secret.md"), "# Secret\n");
        await using var client = await McpTestClient.StartAsync(root);

        var (json, isError) = await client.CallAsync("validate", new JsonObject { ["templatePath"] = "../secret.md" });

        Assert.True(isError);
        Assert.Contains("outside the root", json["error"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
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

        Assert.True(isError);
        Assert.Contains("Writing is disabled", json["error"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(scope.Path));
    }

    [Fact]
    public async Task ToolsCall_UnknownTool_IsAProtocolError()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var error = await client.RequestErrorAsync("tools/call", new JsonObject { ["name"] = "approve", ["arguments"] = new JsonObject() });

        Assert.Contains("Unknown tool 'approve'", error.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PromptsList_ListsAuthorTemplate_WhoseTextNamesTheToolsInTheOrderOfTheLoop()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var prompts = (await client.RequestAsync("prompts/list")).GetProperty("prompts").EnumerateArray().ToList();
        Assert.Equal("author-template", Assert.Single(prompts).GetProperty("name").GetString());

        var prompt = await client.RequestAsync("prompts/get", new JsonObject { ["name"] = "author-template" });
        var text = prompt.GetProperty("messages")[0].GetProperty("content").GetProperty("text").GetString()!;
        var positions = new[] { "`schema`", "`validate`", "`fix`", "`check`", "`snapshot`" }
            .Select(tool => text.IndexOf(tool, StringComparison.Ordinal))
            .ToList();
        Assert.All(positions, position => Assert.True(position >= 0, text));
        Assert.Equal(positions.Order(), positions);
        Assert.Contains("cases: true", text, StringComparison.Ordinal);
        Assert.Contains("--approve", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resources_ListTheFormatChecksAndLayoutReport_ReadFromTheDocs()
    {
        using var scope = new TempDirectory();
        await using var client = await McpTestClient.StartAsync(scope.Path);

        var uris = (await client.RequestAsync("resources/list")).GetProperty("resources").EnumerateArray()
            .Select(resource => resource.GetProperty("uri").GetString())
            .ToList();
        Assert.Equal(["netpdf://docs/template-format", "netpdf://docs/checks", "netpdf://docs/layout-report"], uris);

        async Task<string> Read(string uri) => (await client.RequestAsync("resources/read", new JsonObject { ["uri"] = uri }))
            .GetProperty("contents")[0].GetProperty("text").GetString()!;
        var docs = Path.Combine(RepositoryRoot(), "docs", "templating");
        Assert.Equal(
            File.ReadAllText(Path.Combine(docs, "template-format.md")).ReplaceLineEndings("\n"),
            (await Read("netpdf://docs/template-format")).ReplaceLineEndings("\n"));
        var checks = await Read("netpdf://docs/checks");
        Assert.StartsWith("## Checks\n", checks, StringComparison.Ordinal);
        Assert.Contains("checks:", checks, StringComparison.Ordinal);
        Assert.DoesNotContain("\n## ", checks, StringComparison.Ordinal);
        Assert.StartsWith("# ", await Read("netpdf://docs/layout-report"), StringComparison.Ordinal);
    }

    // ---- confinement ----

    [Fact]
    public void Root_Resolve_RefusesDotDotEscapesAndAbsolutePathsOutside_AndAcceptsPathsInside()
    {
        using var scope = new TempDirectory();
        var root = new McpRoot(Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName);

        Assert.Equal(Path.Combine(root.FullPath, "a", "b.md"), root.Resolve(Path.Combine("a", "..", "a", "b.md"), "templatePath"));
        Assert.Throws<McpPathException>(() => root.Resolve(Path.Combine("..", "..", "secrets", "template.md"), "templatePath"));
        Assert.Throws<McpPathException>(() => root.Resolve(Path.Combine(scope.Path, "other.md"), "templatePath"));
        Assert.Throws<McpPathException>(() => root.Resolve(Path.Combine(scope.Path, "root-sibling", "x.md"), "templatePath"));
    }

    [Fact]
    public void Root_Resolve_RefusesASymbolicLinkPointingOutside()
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

        Assert.Throws<McpPathException>(() => root.Resolve(Path.Combine("link", "secret.md"), "templatePath"));
        var outcome = tools.Call("validate", Arguments(new JsonObject { ["templatePath"] = "link/secret.md" }), CancellationToken.None);
        Assert.True(outcome.IsError);
        Assert.Contains("outside the root", outcome.Json, StringComparison.Ordinal);
    }

    [Fact]
    public void ConfinedFileSystem_ReadOnly_RefusesEveryWrite_AndHidesFilesOutsideTheRoot()
    {
        using var scope = new TempDirectory();
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "outside.txt"), "x");
        var fileSystem = new ConfinedFileSystem(new McpRoot(rootPath), allowWrite: false);

        Assert.False(fileSystem.FileExists(Path.Combine("..", "outside.txt")));
        Assert.Throws<McpPathException>(() => fileSystem.OpenRead(Path.Combine("..", "outside.txt")));
        Assert.Throws<UnauthorizedAccessException>(() => fileSystem.OpenWrite("new.txt"));
        Assert.Throws<UnauthorizedAccessException>(() => fileSystem.CreateDirectory("folder"));
        Assert.Throws<UnauthorizedAccessException>(() => fileSystem.DeleteFile("new.txt"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(rootPath));
    }

    [Fact]
    public void Assets_OutsideTheRoot_AreRefused()
    {
        using var scope = new TempDirectory();
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        var tools = new NetPdfTools(new McpRoot(rootPath), allowWrite: false);

        var outcome = tools.Call("validate", Arguments(new JsonObject { ["template"] = "# Quote\n", ["assets"] = ".." }), CancellationToken.None);

        Assert.True(outcome.IsError);
        Assert.Contains("outside the root", outcome.Json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("relative image")]
    [InlineData("absolute image")]
    [InlineData("image from the data")]
    [InlineData("font")]
    public void TemplateAssets_OutsideTheRoot_AreRefused(string kind)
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

        Assert.True(outcome.IsError, outcome.Json);
        Assert.False(inside.IsError, inside.Json);
    }

    [Fact]
    public void Render_WithAllowWrite_WritesThePdf_AndOverwritesOnlyWithForce()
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
        Assert.False(first.IsError, first.Json);
        var pdf = Path.Combine(scope.Path, "out", "quote.pdf");
        Assert.True(File.Exists(pdf));
        Assert.Contains("quote.pdf", JsonNode.Parse(first.Json)!["files"]![0]!.GetValue<string>(), StringComparison.Ordinal);

        var again = tools.Call("render", Arguments(Render(force: false)), CancellationToken.None);
        Assert.True(again.IsError);
        Assert.Contains("already exists", again.Json, StringComparison.Ordinal);
        Assert.Contains("force: true", again.Json, StringComparison.Ordinal);

        Assert.False(tools.Call("render", Arguments(Render(force: true)), CancellationToken.None).IsError);
    }

    [Fact]
    public void Render_OutputOutsideTheRoot_IsRefused()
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

        Assert.True(outcome.IsError);
        Assert.Contains("outside the root", outcome.Json, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(scope.Path, "quote.pdf")));
    }

    // ---- tools ----

    [Fact]
    public void Snapshot_ComparesInMemory_ReturnsStatesAndReceivedSvgs_AndWritesNothing()
    {
        using var scope = new TempDirectory();
        var template = Path.Combine(scope.Path, "quote.md");
        var data = Path.Combine(scope.Path, "quote.json");
        File.WriteAllText(template, "# Quote {{ number }}\n");
        File.WriteAllText(data, """[{ "number": "Q-1" }]""");
        var approved = Path.Combine(scope.Path, "approved");
        Assert.Equal(0, RunCli("template", "snapshot", "--template", template, "--data", data, "--approved", approved, "--approve").ExitCode);
        File.WriteAllText(template, "# Offer {{ number }}\n");
        var before = Listing(scope.Path);
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: true);

        var outcome = tools.Call("snapshot", Arguments(new JsonObject
        {
            ["templatePath"] = "quote.md",
            ["dataPath"] = "quote.json",
            ["approved"] = "approved",
        }), CancellationToken.None);

        Assert.False(outcome.IsError, outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        var page = Assert.Single(json["pages"]!.AsArray())!;
        Assert.Equal("changed", page["state"]!.GetValue<string>());
        Assert.Equal("quote.page-1.svg", page["file"]!.GetValue<string>());
        Assert.StartsWith("<svg", page["received"]!.GetValue<string>().TrimStart(), StringComparison.Ordinal);
        Assert.Equal(1, json["summary"]!["changed"]!.GetValue<int>());
        Assert.Equal(before, Listing(scope.Path));
    }

    [Fact]
    public void Fix_ReturnsTheFixedText_AndLeavesTheFileAlone()
    {
        using var scope = new TempDirectory();
        var path = Path.Combine(scope.Path, "quote.md");
        var original = Declaration + "Dear {{ customer.nmae }}, total {{ total | currncy:EUR }}\n";
        File.WriteAllText(path, original);
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: true);

        var outcome = tools.Call("fix", Arguments(new JsonObject { ["templatePath"] = "quote.md" }), CancellationToken.None);

        Assert.False(outcome.IsError, outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        Assert.True(json["changed"]!.GetValue<bool>());
        Assert.True(json["valid"]!.GetValue<bool>());
        Assert.Contains("{{ customer.name }}", json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("currency:EUR", json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(2, json["applied"]!.AsArray().Count);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void TemplateError_IsAToolResultWithTheDiagnostics()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("schema", Arguments(new JsonObject { ["template"] = "Total: {{ total | currncy:EUR }}\n" }), CancellationToken.None);

        Assert.True(outcome.IsError);
        var json = JsonNode.Parse(outcome.Json)!;
        Assert.False(string.IsNullOrWhiteSpace(json["error"]!.GetValue<string>()));
        var diagnostic = Assert.Single(json["diagnostics"]!.AsArray())!;
        Assert.Equal("currency", diagnostic["fixes"]![0]!["edits"]![0]!["newText"]!.GetValue<string>());
    }

    [Fact]
    public void MissingTemplate_AndWrongArgumentTypes_AreToolErrors()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var missing = tools.Call("validate", Arguments([]), CancellationToken.None);
        var wrongType = tools.Call("schema", Arguments(new JsonObject { ["template"] = "# Q\n", ["record"] = "yes" }), CancellationToken.None);

        Assert.True(missing.IsError);
        Assert.Contains("templatePath", missing.Json, StringComparison.Ordinal);
        Assert.True(wrongType.IsError);
        Assert.Contains("'record' must be true or false", wrongType.Json, StringComparison.Ordinal);
    }

    [Fact]
    public void Explain_ReturnsTheOutline()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("explain", Arguments(new JsonObject { ["template"] = "# Quote\n\nTotal due\n---\n" }), CancellationToken.None);

        Assert.False(outcome.IsError, outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        Assert.Equal("template.md", json["template"]!.GetValue<string>());
        Assert.NotEmpty(json["outline"]!.AsArray());
        Assert.Contains(json["warnings"]!.AsArray(), warning => warning!["code"]!.GetValue<string>() == "SETEXT_HEADING");
    }

    [Fact]
    public void Explain_TemplateTextWithABrand_ResolvesItInTheRoot_AndListsTheEffectiveLook()
    {
        using var scope = new TempDirectory();
        File.WriteAllText(Path.Combine(scope.Path, "acme.yml"), "theme:\n  accentColor: \"#C8102E\"\n");
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("explain", Arguments(new JsonObject { ["template"] = "---\nbrand: acme.yml\n---\n# Quote\n" }), CancellationToken.None);

        Assert.False(outcome.IsError, outcome.Json);
        var json = JsonNode.Parse(outcome.Json)!;
        Assert.Equal("acme.yml", json["brand"]!.GetValue<string>());
        Assert.Contains(json["effective"]!.AsArray(), value =>
            value!["key"]!.GetValue<string>() == "theme.accentColor" &&
            value["value"]!.GetValue<string>() == "#C8102E" &&
            value["source"]!.GetValue<string>() == "brand acme.yml");
    }

    [Fact]
    public void Validate_BrandOutsideTheRoot_IsNotRead()
    {
        using var scope = new TempDirectory();
        var rootPath = Directory.CreateDirectory(Path.Combine(scope.Path, "root")).FullName;
        File.WriteAllText(Path.Combine(scope.Path, "acme.yml"), "theme:\n  fontSize: 10\n");
        var tools = new NetPdfTools(new McpRoot(rootPath), allowWrite: false);

        var outcome = tools.Call("validate", Arguments(new JsonObject { ["template"] = "---\nbrand: ../acme.yml\n---\n# Quote\n" }), CancellationToken.None);

        Assert.Contains("'../acme.yml'", outcome.Json, StringComparison.Ordinal);
        Assert.Contains("\"valid\": false", outcome.Json, StringComparison.Ordinal);
    }

    [Fact]
    public void Complete_AtAFilterPosition_OffersTheFilters_AndSnippetsListsTheCatalogue()
    {
        using var scope = new TempDirectory();
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("complete", Arguments(new JsonObject { ["template"] = "Total: {{ total | }}\n", ["line"] = 1, ["column"] = 19 }), CancellationToken.None);
        var snippets = tools.Call("snippets", Arguments([]), CancellationToken.None);

        Assert.False(outcome.IsError, outcome.Json);
        var labels = JsonNode.Parse(outcome.Json)!["completions"]!.AsArray().Select(item => item!["label"]!.GetValue<string>()).ToList();
        Assert.Contains("currency", labels);
        Assert.Equal(18, JsonNode.Parse(outcome.Json)!["offset"]!.GetValue<int>());
        Assert.NotEmpty(JsonNode.Parse(snippets.Json)!["snippets"]!.AsArray());
    }

    [Fact]
    public void Complete_TakesSampleDataFromDataPath()
    {
        using var scope = new TempDirectory();
        File.WriteAllText(Path.Combine(scope.Path, "sample.json"), """[{ "customer": { "name": "Ada" } }]""");
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("complete", Arguments(new JsonObject { ["template"] = "Dear {{ cus\n", ["line"] = 1, ["column"] = 12, ["dataPath"] = "sample.json" }), CancellationToken.None);
        var outside = tools.Call("complete", Arguments(new JsonObject { ["template"] = "{{ \n", ["offset"] = 3, ["dataPath"] = "../sample.json" }), CancellationToken.None);

        Assert.False(outcome.IsError, outcome.Json);
        Assert.Contains(JsonNode.Parse(outcome.Json)!["completions"]!.AsArray(), item => item!["label"]!.GetValue<string>().StartsWith("customer", StringComparison.Ordinal));
        Assert.True(outside.IsError);
        Assert.Contains("outside the root", outside.Json, StringComparison.Ordinal);
    }

    [Fact]
    public void Complete_InABrandFile_OffersTheLookKeysOnly()
    {
        using var scope = new TempDirectory();
        File.WriteAllText(Path.Combine(scope.Path, "brand.yml"), "");
        var tools = new NetPdfTools(new McpRoot(scope.Path), allowWrite: false);

        var outcome = tools.Call("complete", Arguments(new JsonObject { ["templatePath"] = "brand.yml", ["offset"] = 0 }), CancellationToken.None);
        var withData = tools.Call("complete", Arguments(new JsonObject { ["templatePath"] = "brand.yml", ["offset"] = 0, ["data"] = "[]" }), CancellationToken.None);

        Assert.False(outcome.IsError, outcome.Json);
        var labels = JsonNode.Parse(outcome.Json)!["completions"]!.AsArray().Select(item => item!["label"]!.GetValue<string>()).ToList();
        Assert.Contains("theme", labels);
        Assert.Contains("locked", labels);
        Assert.DoesNotContain("data", labels);
        Assert.DoesNotContain("checks", labels);
        Assert.True(withData.IsError);
    }

    // ---- contract: the same JSON as the CLI ----

    [Fact]
    public void Validate_EqualsTheCliJson()
    {
        var (tools, template, data) = InvoiceExample();

        var outcome = tools.Call("validate", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json" }), CancellationToken.None);
        var cli = RunCli("template", "validate", "--template", template, "--data", data, "--format", "json");

        Assert.False(outcome.IsError, outcome.Json);
        Assert.Equal(cli.Output, outcome.Json);
    }

    [Fact]
    public void CheckCases_EqualsTheCliJson()
    {
        var (tools, template, _) = InvoiceExample();

        var outcome = tools.Call("check", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["cases"] = true }), CancellationToken.None);
        var cli = RunCli("template", "check", "--template", template, "--cases", "--format", "json");

        Assert.False(outcome.IsError, outcome.Json);
        Assert.Equal(cli.Output, outcome.Json);
        Assert.NotEmpty(JsonNode.Parse(outcome.Json)!["records"]!.AsArray());
    }

    [Fact]
    public void Layout_EqualsTheCliJson_AndFiltersPagesAndEvents()
    {
        var (tools, template, data) = InvoiceExample();

        var outcome = tools.Call("layout", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json", ["index"] = 1 }), CancellationToken.None);
        var cli = RunCli("template", "layout", "--template", template, "--data", data, "--index", "1");
        var eventsOnly = tools.Call("layout", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json", ["eventsOnly"] = true }), CancellationToken.None);
        var noPages = tools.Call("layout", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["dataPath"] = "data/invoices.batch.json", ["pages"] = new JsonArray(99) }), CancellationToken.None);

        Assert.Equal(cli.Output, outcome.Json);
        Assert.Null(JsonNode.Parse(eventsOnly.Json)!["pages"]);
        Assert.NotNull(JsonNode.Parse(eventsOnly.Json)!["events"]);
        Assert.Empty(JsonNode.Parse(noPages.Json)!["pages"]!.AsArray());
        Assert.Empty(JsonNode.Parse(noPages.Json)!["events"]!.AsArray());
    }

    [Fact]
    public void SchemaAndCases_EqualTheCliOutput()
    {
        var (tools, template, data) = InvoiceExample();
        using var scope = new TempDirectory();
        var casesFile = Path.Combine(scope.Path, "cases.json");

        var schema = tools.Call("schema", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md" }), CancellationToken.None);
        var cases = tools.Call("cases", Arguments(new JsonObject { ["templatePath"] = "templates/invoice.md", ["samplePath"] = "data/invoices.single.json", ["many"] = 5 }), CancellationToken.None);
        var cliSchema = RunCli("template", "schema", "--template", template);
        Assert.Equal(0, RunCli("template", "cases", "--template", template, "--sample", Path.Combine(Path.GetDirectoryName(data)!, "invoices.single.json"), "--many", "5", "--output", casesFile).ExitCode);

        Assert.Equal(cliSchema.Output, schema.Json);
        Assert.Equal(File.ReadAllText(casesFile), cases.Json);
    }

    // ---- the process ----

    [Fact]
    public async Task Process_NetpdfMcp_AnswersEveryLineOnStdout_AndLogsOnStderr()
    {
        var dll = Path.Combine(RepositoryRoot(), "Net.Code.Pdf", "bin", Configuration(), "net11.0", "netpdf.dll");
        Assert.True(File.Exists(dll), $"Build the CLI first: {dll}");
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
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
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
        while (await process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken) is { } line)
        {
            lines.Add(line);
        }

        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, process.ExitCode);
        var responses = lines.Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToDictionary(response => response.GetProperty("id").GetInt32());
        Assert.Equal([1, 2, 3, 4, 5], responses.Keys.Order());
        Assert.Equal(ToolNames.Length, responses[2].GetProperty("result").GetProperty("tools").GetArrayLength());
        Assert.False(responses[3].GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Contains("currency", responses[3].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.True(responses[4].GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Contains("outside the root", responses[4].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.True(responses[5].GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Contains("Writing is disabled", responses[5].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Contains("read-only", await stderr, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(scope.Path));
    }

    [Fact]
    public async Task Command_RootThatIsNotADirectory_FailsWithExitCodeOne()
    {
        using var scope = new TempDirectory();
        var error = new StringWriter();

        var exitCode = await new McpCommand(error).RunAsync(Path.Combine(scope.Path, "missing"), allowWrite: false, TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Contains("--root", error.ToString(), StringComparison.Ordinal);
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
            Assert.True(response.TryGetProperty("result", out var result), response.ToString());
            return result.Clone();
        }

        public async Task<JsonElement> RequestErrorAsync(string method, JsonObject? parameters = null)
        {
            var response = await ExchangeAsync(method, parameters);
            Assert.True(response.TryGetProperty("error", out var error), response.ToString());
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
            var cancellationToken = TestContext.Current.CancellationToken;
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
