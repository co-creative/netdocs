using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Svg;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The SVG painter's options for the playground's live preview (openspec playground, "Live rendering in the browser"
/// and "Source navigation in the preview"): source attributes and fonts written once per document.
/// </summary>
public sealed partial class SvgPreviewTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly SvgPaintOptions Preview = new() { SourceAttributes = true, SharedFonts = true };

    [Test]
    public async Task SourceAttributes_GiveEveryTextItsLine_AndThePlaceholderRangesWithTheirDataPaths()
    {
        var template = DocumentTemplate.Parse("# Title\n\nHello {{ name }}, from {{ city }}.\n");

        var preview = template.Preview(Record("""{ "name": "Ann", "city": "Ghent" }"""), RenderSettings.Default, new SvgPaintOptions { SourceAttributes = true }, TestContext.Current!.Execution.CancellationToken);

        var texts = XDocument.Parse(await Assert.That(preview.Svg.Pages).HasSingleItem()).Descendants(Svg + "text").ToArray();
        var title = await Assert.That(texts).HasSingleItem(text => text.Value == "Title");
        await Assert.That(title.Attribute("data-line")!.Value).IsEqualTo("1");
        Assert.Null(title.Attribute("data-segments"));
        var hello = await Assert.That(texts).HasSingleItem(text => text.Value.StartsWith("Hello", StringComparison.Ordinal));
        await Assert.That(hello.Attribute("data-line")!.Value).IsEqualTo("3");
        var segments = JsonDocument.Parse(hello.Attribute("data-segments")!.Value).RootElement.EnumerateArray()
            .Select(segment => (Offset: segment[0].GetInt32(), Length: segment[1].GetInt32(), Path: segment[2].GetString()))
            .ToArray();
        await Assert.That(segments).IsEquivalentTo(new (int Offset, int Length, string? Path)[] { (6, 3, "name"), (16, 5, "city") }, CollectionOrdering.Matching);
        await Assert.That(hello.Value.Substring(segments[0].Offset, segments[0].Length)).IsEqualTo("Ann");
    }

    [Test]
    public async Task SourceAttributes_AreJsonInsideWellFormedXml()
    {
        var template = DocumentTemplate.Parse("{{ a }}\n");
        var preview = template.Preview(Record("""{ "a": "x" }"""), RenderSettings.Default, new SvgPaintOptions { SourceAttributes = true }, TestContext.Current!.Execution.CancellationToken);

        // Parses as XML and the attribute as JSON.
        var text = XDocument.Parse(preview.Svg.Pages[0]).Descendants(Svg + "text").Single(text => text.Attribute("data-segments") is not null);
        await Assert.That(JsonDocument.Parse(text.Attribute("data-segments")!.Value).RootElement[0][2].GetString()).IsEqualTo("a");
    }

    [Test]
    public async Task DefaultOptions_WriteTheSnapshotForm()
    {
        var template = LoadExample("letterhead", "letterhead.md");
        var record = Records("letterhead", "letter.json")[0];

        var snapshot = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);
        var preview = template.Preview(record, RenderSettings.Default, SvgPaintOptions.Default, TestContext.Current!.Execution.CancellationToken);

        await Assert.That(preview.Svg.Pages).IsEquivalentTo(snapshot, CollectionOrdering.Matching);
        await Assert.That(preview.Svg.FontFaces).IsEmpty();
        await Assert.That(snapshot[0]).DoesNotContain("data-line", StringComparison.Ordinal);
    }

    [Test]
    public async Task SharedFonts_WriteTheFacesOnce_AndEveryFamilyAPageUsesIsAmongThem()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.batch.json").MaxBy(record => record.GetProperty("items").GetArrayLength());

        var preview = template.Preview(record, RenderSettings.Default, Preview, TestContext.Current!.Execution.CancellationToken);

        foreach (var page in preview.Svg.Pages)
        {
            await Assert.That(page).DoesNotContain("@font-face", StringComparison.Ordinal);
        }
        var families = FaceFamilies().Matches(preview.Svg.FontFaces).Select(match => match.Groups[1].Value).ToArray();
        await Assert.That(families.Length).IsEqualTo(2);
        foreach (var family in families)
        {
            await Assert.That(family).Matches("^np-[0-9a-f]{8}$");
        }
        var used = preview.Svg.Pages
            .SelectMany(page => XDocument.Parse(page).Descendants(Svg + "text"))
            .Select(text => text.Attribute("font-family")!.Value)
            .Distinct();
        foreach (var family in used)
        {
            await Assert.That(families).Contains(family);
        }
        await Assert.That(preview.Svg.UsesStandardFonts).IsFalse();
    }

    [Test]
    public async Task SharedFonts_KeepTheirFamilyName_WhenAnotherFontComesFirst()
    {
        const string FrontMatter = "---\nfonts:\n  Lato:\n    regular: ../fonts/Lato-Regular.ttf\n    bold: ../fonts/Lato-Bold.ttf\ntheme:\n  fontName: Lato\n---\n";
        string FamilyOfPlain(string body)
        {
            var template = DocumentTemplate.Parse(FrontMatter + body, Options("invoices"));
            var page = template.Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current!.Execution.CancellationToken).Svg.Pages[0];
            return XDocument.Parse(page).Descendants(Svg + "text").First(text => text.Value.Contains("plain", StringComparison.Ordinal)).Attribute("font-family")!.Value;
        }

        await Assert.That(FamilyOfPlain("**bold**\n\nplain\n")).IsEqualTo(FamilyOfPlain("plain **bold**\n"));
    }

    [Test]
    public async Task FontCache_ReusesTheRule_WhileTheCharactersStayTheSame()
    {
        var cache = new SvgFontFaceCache();
        var calls = 0;
        string Create()
        {
            calls++;
            return "rule" + calls;
        }

        await Assert.That(cache.GetOrAdd("np-1", 10, [65, 66], Create)).IsEqualTo("rule1");
        await Assert.That(cache.GetOrAdd("np-1", 10, [65, 66], Create)).IsEqualTo("rule1");
        await Assert.That(cache.GetOrAdd("np-1", 10, [65, 66, 67], Create)).IsEqualTo("rule2");
        await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    public async Task FontCache_GivesTheSameFacesAsWithout()
    {
        var template = LoadExample("letterhead", "letterhead.md");
        var record = Records("letterhead", "letter.json")[0];
        var cached = Preview with { FontCache = new SvgFontFaceCache() };

        var expected = template.Preview(record, RenderSettings.Default, Preview, TestContext.Current!.Execution.CancellationToken).Svg.FontFaces;

        await Assert.That(template.Preview(record, RenderSettings.Default, cached, TestContext.Current!.Execution.CancellationToken).Svg.FontFaces).IsEqualTo(expected);
        await Assert.That(template.Preview(record, RenderSettings.Default, cached, TestContext.Current!.Execution.CancellationToken).Svg.FontFaces).IsEqualTo(expected);
    }

    [Test]
    [Arguments("---\ntheme:\n  fontName: Helvetica\n---\nText\n")]
    [Arguments("Text\n")]
    public async Task UsesStandardFonts_WhenAStandardFontWritesText(string text)
    {
        var preview = DocumentTemplate.Parse(text).Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current!.Execution.CancellationToken);

        await Assert.That(preview.Svg.UsesStandardFonts).IsTrue();
        await Assert.That(preview.Svg.FontFaces).IsEmpty();
    }

    [Test]
    public async Task Preview_GivesTheLayoutReportAndTheChecks_OfTheSameLayout()
    {
        var template = DocumentTemplate.Parse("---\nchecks:\n  - pages: { max: 1 }\n---\nHello\n");

        var preview = template.Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current!.Execution.CancellationToken);

        await Assert.That(preview.Report.Pages.Count).IsEqualTo(preview.Svg.Pages.Count);
        var check = await Assert.That(preview.Checks!.Results).HasSingleItem();
        await Assert.That(check.Outcome).IsEqualTo(CheckOutcome.Passed);
        Assert.Null(DocumentTemplate.Parse("Hello\n").Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current!.Execution.CancellationToken).Checks);
    }

    private static JsonElement Record(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static TemplateOptions Options(string example) => new()
    {
        Assets = new DirectoryAssetProvider(
            TemplateRenderingIntegrationTests.ExamplePath(),
            TemplateRenderingIntegrationTests.ExamplePath(example, "templates")),
    };

    private static DocumentTemplate LoadExample(string example, string templateFile) =>
        DocumentTemplate.Load(TemplateRenderingIntegrationTests.ExamplePath(example, "templates", templateFile), Options(example));

    private static List<JsonElement> Records(string example, string dataFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath(example, "data", dataFile)));
        return document.RootElement.EnumerateArray().Select(record => record.Clone()).ToList();
    }

    [GeneratedRegex("@font-face\\{font-family:\"([^\"]+)\"")]
    private static partial Regex FaceFamilies();
}
