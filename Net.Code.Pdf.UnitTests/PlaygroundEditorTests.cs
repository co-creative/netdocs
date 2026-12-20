using System.Text.Json;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Playground;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The playground's editors (openspec/changes/playground-editor): what <see cref="EditorBridge"/> gives the
/// JavaScript editors, and that the editor script uses only the vendored bundle.
/// </summary>
public sealed partial class PlaygroundEditorTests
{
    private static readonly string WebRoot = Path.Combine(RepositoryRoot(), "Net.Code.Pdf.Playground", "wwwroot");

    [Fact]
    public void Complete_GivesTheCompletionsAsJson()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(bridge.Complete("# Hi\n\n:::", 9, "[{}]", false));

        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(["paragraph", "image", "spacer", "pageBreak", "table", "if", "each"], items.Select(item => item.GetProperty("label").GetString()));
        var table = items[4];
        Assert.Equal("directive", table.GetProperty("kind").GetString());
        Assert.Equal("table ", table.GetProperty("insert").GetString());
        Assert.Equal(9, table.GetProperty("from").GetInt32());
        Assert.Equal(9, table.GetProperty("to").GetInt32());
        Assert.False(table.GetProperty("snippet").GetBoolean());
    }

    [Fact]
    public void Complete_OnRequest_OffersDirectiveNamesOnAClosingLine()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);
        const string Template = ":::if condition=x\nText\n:::";

        using var typing = JsonDocument.Parse(bridge.Complete(Template, Template.Length, "[{}]", false));
        using var requested = JsonDocument.Parse(bridge.Complete(Template, Template.Length, "[{}]", true));

        Assert.Empty(typing.RootElement.EnumerateArray());
        Assert.Contains(requested.RootElement.EnumerateArray(), item => item.GetProperty("label").GetString() == "table");
    }

    [Fact]
    public void EditorScript_PassesWhetherCompletionWasRequested()
    {
        var script = File.ReadAllText(Path.Combine(WebRoot, "js", "editors.js"));

        Assert.Matches(@"invokeMethodAsync\(\s*""Complete""[^;]*context\.explicit\)\)", script);
    }

    [Fact]
    public void Complete_FieldsComeFromTheEditorsData()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(bridge.Complete("Dear {{ customer.", 17, """[{ "customer": { "name": "Ada" } }]""", false));

        var item = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(("name", "field"), (item.GetProperty("label").GetString(), item.GetProperty("kind").GetString()));
    }

    [Fact]
    public async Task Diagnose_GivesTemplateAndDataDiagnosticsAsJson()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(await bridge.Diagnose("# Quote\n\n:::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n", "[\n  { \"a\": 1 }\n"));

        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(("template", 3, "error", "TEMPLATE"), Read(items[0]));
        Assert.Contains("Did you mean 'rowsFrom'?", items[0].GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(("data", 3, "error", "JSON"), Read(items[1]));
    }

    [Fact]
    public async Task Diagnose_GivesRangesAndFixes_ForQuickActions()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(await bridge.Diagnose("Total: {{ total | currncy:EUR }}\n", "[{}]"));

        var item = Assert.Single(json.RootElement.EnumerateArray());
        var range = item.GetProperty("range");
        Assert.Equal((1, 19, 1, 26), (range.GetProperty("line").GetInt32(), range.GetProperty("column").GetInt32(), range.GetProperty("endLine").GetInt32(), range.GetProperty("endColumn").GetInt32()));
        var fix = Assert.Single(item.GetProperty("fixes").EnumerateArray());
        Assert.Equal("Replace 'currncy' with 'currency'", fix.GetProperty("title").GetString());
        Assert.True(fix.GetProperty("safe").GetBoolean());
        var edit = Assert.Single(fix.GetProperty("edits").EnumerateArray());
        Assert.Equal((1, 19, 1, 26, "currency"), (edit.GetProperty("line").GetInt32(), edit.GetProperty("column").GetInt32(), edit.GetProperty("endLine").GetInt32(), edit.GetProperty("endColumn").GetInt32(), edit.GetProperty("newText").GetString()));
    }

    [Fact]
    public async Task Diagnose_DataDiagnostics_HaveNoRange()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(await bridge.Diagnose("# T\n", "[\n  { \"a\": 1 }\n"));

        var item = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("range").ValueKind);
        Assert.Empty(item.GetProperty("fixes").EnumerateArray());
    }

    [Fact]
    public async Task Diagnose_EverySample_HasNoErrors()
    {
        // No font is fetched yet: Diagnose fetches the template's fonts before it reports, as in the browser.
        var fetched = new List<string>();
        var bridge = new EditorBridge(PlaygroundTestAssets.Fetching(fetched), (_, _) => Task.CompletedTask);

        foreach (var sample in Samples.All)
        {
            using var json = JsonDocument.Parse(await bridge.Diagnose(sample.Template, sample.Data));
            Assert.DoesNotContain(json.RootElement.EnumerateArray(), item => item.GetProperty("severity").GetString() == "error");
        }

        Assert.Contains("Lato-Regular.ttf", fetched);
        Assert.Equal(fetched.Distinct().Count(), fetched.Count);
    }

    [Fact]
    public async Task TextChanged_PassesTheTextOn()
    {
        (string, string)? received = null;
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (template, data) =>
        {
            received = (template, data);
            return Task.CompletedTask;
        });

        await bridge.TextChanged("# T", "[]");

        Assert.Equal(("# T", "[]"), received);
    }

    [Fact]
    public void EditorScript_ImportsOnlyWhatTheBundleExports()
    {
        var script = File.ReadAllText(Path.Combine(WebRoot, "js", "editors.js"));
        var bundle = File.ReadAllText(Path.Combine(WebRoot, "lib", "codemirror", "editor.js"));

        var import = ImportFromBundle().Match(script);
        Assert.True(import.Success, "editors.js imports from ../lib/codemirror/editor.js");
        var exported = BundleExports().Match(bundle);
        Assert.True(exported.Success, "The bundle ends with its export list.");
        var exports = exported.Groups["list"].Value.Split(',')
            .Select(item => item.Contains(" as ", StringComparison.Ordinal) ? item[(item.IndexOf(" as ", StringComparison.Ordinal) + 4)..] : item)
            .Select(name => name.Trim())
            .ToHashSet(StringComparer.Ordinal);
        foreach (var name in import.Groups["names"].Value.Split(',').Select(name => name.Trim()).Where(name => name.Length != 0))
        {
            Assert.Contains(name, exports);
        }
    }

    [Fact]
    public void Page_LoadsNothingFromACdn()
    {
        foreach (var file in new[] { Path.Combine(WebRoot, "index.html"), Path.Combine(WebRoot, "js", "editors.js") })
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotMatch(@"(src|href)=""https?://|import[^;]*from\s+""https?://|import\(\s*""https?://", text);
        }
    }

    private static (string?, int, string?, string?) Read(JsonElement item) =>
        (item.GetProperty("target").GetString(), item.GetProperty("line").GetInt32(), item.GetProperty("severity").GetString(), item.GetProperty("code").GetString());

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Net.Code.Pdf.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (Net.Code.Pdf.slnx) not found.");
    }

    [GeneratedRegex(@"import\s*\{(?<names>[^}]*)\}\s*from\s*""\.\./lib/codemirror/editor\.js""")]
    private static partial Regex ImportFromBundle();

    [GeneratedRegex(@"export\s*\{(?<list>[^}]*)\}\s*;?\s*$")]
    private static partial Regex BundleExports();
}
