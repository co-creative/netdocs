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

    [Test]
    public async Task Complete_GivesTheCompletionsAsJson()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(bridge.Complete("# Hi\n\n:::", 9, "[{}]", false));

        var items = json.RootElement.EnumerateArray().ToList();
        await Assert.That(items.Select(item => item.GetProperty("label").GetString())).IsEquivalentTo(new string?[] { "paragraph", "image", "spacer", "pageBreak", "page", "table", "group", "columns", "column", "heading", "divider", "if", "each", "toc", "footnotes" }, CollectionOrdering.Matching);
        var table = items[5];
        await Assert.That(table.GetProperty("kind").GetString()).IsEqualTo("directive");
        await Assert.That(table.GetProperty("insert").GetString()).IsEqualTo("table ");
        await Assert.That(table.GetProperty("from").GetInt32()).IsEqualTo(9);
        await Assert.That(table.GetProperty("to").GetInt32()).IsEqualTo(9);
        await Assert.That(table.GetProperty("snippet").GetBoolean()).IsFalse();
    }

    [Test]
    public async Task Complete_OnRequest_OffersDirectiveNamesOnAClosingLine()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);
        const string Template = ":::if condition=x\nText\n:::";

        using var typing = JsonDocument.Parse(bridge.Complete(Template, Template.Length, "[{}]", false));
        using var requested = JsonDocument.Parse(bridge.Complete(Template, Template.Length, "[{}]", true));

        await Assert.That(typing.RootElement.EnumerateArray()).IsEmpty();
        await Assert.That(requested.RootElement.EnumerateArray()).Contains(item => item.GetProperty("label").GetString() == "table");
    }

    [Test]
    public async Task EditorScript_PassesWhetherCompletionWasRequested()
    {
        var script = File.ReadAllText(Path.Combine(WebRoot, "js", "editors.js"));

        await Assert.That(script).Matches(@"invokeMethodAsync\(\s*""Complete""[^;]*context\.explicit\)\)");
    }

    [Test]
    public async Task Complete_FieldsComeFromTheEditorsData()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(bridge.Complete("Dear {{ customer.", 17, """[{ "customer": { "name": "Ada" } }]""", false));

        var item = await Assert.That(json.RootElement.EnumerateArray()).HasSingleItem();
        await Assert.That((item.GetProperty("label").GetString(), item.GetProperty("kind").GetString())).IsEqualTo(("name", "field"));
    }

    [Test]
    public async Task Diagnose_GivesTemplateAndDataDiagnosticsAsJson()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(await bridge.Diagnose("# Quote\n\n:::table rowsfrom=lines\n| A |\n|---|\n| {{ a }} |\n:::\n", "[\n  { \"a\": 1 }\n"));

        var items = json.RootElement.EnumerateArray().ToList();
        await Assert.That(items.Count).IsEqualTo(2);
        await Assert.That(Read(items[0])).IsEqualTo(("template", 3, "error", "TEMPLATE"));
        await Assert.That(items[0].GetProperty("message").GetString()).Contains("Did you mean 'rowsFrom'?", StringComparison.Ordinal);
        await Assert.That(Read(items[1])).IsEqualTo(("data", 3, "error", "JSON"));
    }

    [Test]
    public async Task Diagnose_GivesRangesAndFixes_ForQuickActions()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(await bridge.Diagnose("Total: {{ total | currncy:EUR }}\n", "[{}]"));

        var item = await Assert.That(json.RootElement.EnumerateArray()).HasSingleItem();
        var range = item.GetProperty("range");
        await Assert.That((range.GetProperty("line").GetInt32(), range.GetProperty("column").GetInt32(), range.GetProperty("endLine").GetInt32(), range.GetProperty("endColumn").GetInt32())).IsEqualTo((1, 19, 1, 26));
        var fix = await Assert.That(item.GetProperty("fixes").EnumerateArray()).HasSingleItem();
        await Assert.That(fix.GetProperty("title").GetString()).IsEqualTo("Replace 'currncy' with 'currency'");
        await Assert.That(fix.GetProperty("safe").GetBoolean()).IsTrue();
        var edit = await Assert.That(fix.GetProperty("edits").EnumerateArray()).HasSingleItem();
        await Assert.That((edit.GetProperty("line").GetInt32(), edit.GetProperty("column").GetInt32(), edit.GetProperty("endLine").GetInt32(), edit.GetProperty("endColumn").GetInt32(), edit.GetProperty("newText").GetString())).IsEqualTo((1, 19, 1, 26, "currency"));
    }

    [Test]
    public async Task Diagnose_DataDiagnostics_HaveNoRange()
    {
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (_, _) => Task.CompletedTask);

        using var json = JsonDocument.Parse(await bridge.Diagnose("# T\n", "[\n  { \"a\": 1 }\n"));

        var item = await Assert.That(json.RootElement.EnumerateArray()).HasSingleItem();
        await Assert.That(item.GetProperty("range").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(item.GetProperty("fixes").EnumerateArray()).IsEmpty();
    }

    [Test]
    public async Task Diagnose_EverySample_HasNoErrors()
    {
        // No font is fetched yet: Diagnose fetches the template's fonts before it reports, as in the browser.
        var fetched = new List<string>();
        var bridge = new EditorBridge(PlaygroundTestAssets.Fetching(fetched), (_, _) => Task.CompletedTask);

        foreach (var sample in Samples.All)
        {
            using var json = JsonDocument.Parse(await bridge.Diagnose(sample.Template, sample.Data));
            await Assert.That(json.RootElement.EnumerateArray()).DoesNotContain(item => item.GetProperty("severity").GetString() == "error");
        }

        await Assert.That(fetched).Contains("Lato-Regular.ttf");
        await Assert.That(fetched.Count).IsEqualTo(fetched.Distinct().Count());
    }

    [Test]
    public async Task TextChanged_PassesTheTextOn()
    {
        (string, string)? received = null;
        var bridge = new EditorBridge(PlaygroundTestAssets.All, (template, data) =>
        {
            received = (template, data);
            return Task.CompletedTask;
        });

        await bridge.TextChanged("# T", "[]");

        await Assert.That(received).IsEqualTo(("# T", "[]"));
    }

    [Test]
    public async Task EditorScript_ImportsOnlyWhatTheBundleExports()
    {
        var script = File.ReadAllText(Path.Combine(WebRoot, "js", "editors.js"));
        var bundle = File.ReadAllText(Path.Combine(WebRoot, "lib", "codemirror", "editor.js"));

        var import = ImportFromBundle().Match(script);
        await Assert.That(import.Success).IsTrue().Because("editors.js imports from ../lib/codemirror/editor.js");
        var exported = BundleExports().Match(bundle);
        await Assert.That(exported.Success).IsTrue().Because("The bundle ends with its export list.");
        var exports = exported.Groups["list"].Value.Split(',')
            .Select(item => item.Contains(" as ", StringComparison.Ordinal) ? item[(item.IndexOf(" as ", StringComparison.Ordinal) + 4)..] : item)
            .Select(name => name.Trim())
            .ToHashSet(StringComparer.Ordinal);
        foreach (var name in import.Groups["names"].Value.Split(',').Select(name => name.Trim()).Where(name => name.Length != 0))
        {
            await Assert.That(exports).Contains(name);
        }
    }

    [Test]
    public async Task Page_LoadsNothingFromACdn()
    {
        foreach (var file in new[] { Path.Combine(WebRoot, "index.html"), Path.Combine(WebRoot, "js", "editors.js") })
        {
            var text = File.ReadAllText(file);
            await Assert.That(text).DoesNotMatch(@"(src|href)=""https?://|import[^;]*from\s+""https?://|import\(\s*""https?://");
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
