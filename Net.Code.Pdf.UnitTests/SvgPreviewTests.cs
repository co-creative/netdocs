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

    [Fact]
    public void SourceAttributes_GiveEveryTextItsLine_AndThePlaceholderRangesWithTheirDataPaths()
    {
        var template = DocumentTemplate.Parse("# Title\n\nHello {{ name }}, from {{ city }}.\n");

        var preview = template.Preview(Record("""{ "name": "Ann", "city": "Ghent" }"""), RenderSettings.Default, new SvgPaintOptions { SourceAttributes = true }, TestContext.Current.CancellationToken);

        var texts = XDocument.Parse(Assert.Single(preview.Svg.Pages)).Descendants(Svg + "text").ToArray();
        var title = Assert.Single(texts, text => text.Value == "Title");
        Assert.Equal("1", title.Attribute("data-line")!.Value);
        Assert.Null(title.Attribute("data-segments"));
        var hello = Assert.Single(texts, text => text.Value.StartsWith("Hello", StringComparison.Ordinal));
        Assert.Equal("3", hello.Attribute("data-line")!.Value);
        var segments = JsonDocument.Parse(hello.Attribute("data-segments")!.Value).RootElement.EnumerateArray()
            .Select(segment => (Offset: segment[0].GetInt32(), Length: segment[1].GetInt32(), Path: segment[2].GetString()))
            .ToArray();
        Assert.Equal([(6, 3, "name"), (16, 5, "city")], segments);
        Assert.Equal("Ann", hello.Value.Substring(segments[0].Offset, segments[0].Length));
    }

    [Fact]
    public void SourceAttributes_AreJsonInsideWellFormedXml()
    {
        var template = DocumentTemplate.Parse("{{ a }}\n");
        var preview = template.Preview(Record("""{ "a": "x" }"""), RenderSettings.Default, new SvgPaintOptions { SourceAttributes = true }, TestContext.Current.CancellationToken);

        // Parses as XML and the attribute as JSON.
        var text = XDocument.Parse(preview.Svg.Pages[0]).Descendants(Svg + "text").Single(text => text.Attribute("data-segments") is not null);
        Assert.Equal("a", JsonDocument.Parse(text.Attribute("data-segments")!.Value).RootElement[0][2].GetString());
    }

    [Fact]
    public async Task DefaultOptions_WriteTheSnapshotForm()
    {
        var template = LoadExample("letterhead", "letterhead.md");
        var record = Records("letterhead", "letter.json")[0];

        var snapshot = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken);
        var preview = template.Preview(record, RenderSettings.Default, SvgPaintOptions.Default, TestContext.Current.CancellationToken);

        Assert.Equal(snapshot, preview.Svg.Pages);
        Assert.Empty(preview.Svg.FontFaces);
        Assert.DoesNotContain("data-line", snapshot[0], StringComparison.Ordinal);
    }

    [Fact]
    public void SharedFonts_WriteTheFacesOnce_AndEveryFamilyAPageUsesIsAmongThem()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.batch.json").MaxBy(record => record.GetProperty("items").GetArrayLength());

        var preview = template.Preview(record, RenderSettings.Default, Preview, TestContext.Current.CancellationToken);

        Assert.All(preview.Svg.Pages, page => Assert.DoesNotContain("@font-face", page, StringComparison.Ordinal));
        var families = FaceFamilies().Matches(preview.Svg.FontFaces).Select(match => match.Groups[1].Value).ToArray();
        Assert.Equal(2, families.Length);
        Assert.All(families, family => Assert.Matches("^np-[0-9a-f]{8}$", family));
        var used = preview.Svg.Pages
            .SelectMany(page => XDocument.Parse(page).Descendants(Svg + "text"))
            .Select(text => text.Attribute("font-family")!.Value)
            .Distinct();
        Assert.All(used, family => Assert.Contains(family, families));
        Assert.False(preview.Svg.UsesStandardFonts);
    }

    [Fact]
    public void SharedFonts_KeepTheirFamilyName_WhenAnotherFontComesFirst()
    {
        const string FrontMatter = "---\nfonts:\n  Lato:\n    regular: ../fonts/Lato-Regular.ttf\n    bold: ../fonts/Lato-Bold.ttf\ntheme:\n  fontName: Lato\n---\n";
        string FamilyOfPlain(string body)
        {
            var template = DocumentTemplate.Parse(FrontMatter + body, Options("invoices"));
            var page = template.Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current.CancellationToken).Svg.Pages[0];
            return XDocument.Parse(page).Descendants(Svg + "text").First(text => text.Value.Contains("plain", StringComparison.Ordinal)).Attribute("font-family")!.Value;
        }

        Assert.Equal(FamilyOfPlain("plain **bold**\n"), FamilyOfPlain("**bold**\n\nplain\n"));
    }

    [Fact]
    public void FontCache_ReusesTheRule_WhileTheCharactersStayTheSame()
    {
        var cache = new SvgFontFaceCache();
        var calls = 0;
        string Create()
        {
            calls++;
            return "rule" + calls;
        }

        Assert.Equal("rule1", cache.GetOrAdd("np-1", 10, [65, 66], Create));
        Assert.Equal("rule1", cache.GetOrAdd("np-1", 10, [65, 66], Create));
        Assert.Equal("rule2", cache.GetOrAdd("np-1", 10, [65, 66, 67], Create));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void FontCache_GivesTheSameFacesAsWithout()
    {
        var template = LoadExample("letterhead", "letterhead.md");
        var record = Records("letterhead", "letter.json")[0];
        var cached = Preview with { FontCache = new SvgFontFaceCache() };

        var expected = template.Preview(record, RenderSettings.Default, Preview, TestContext.Current.CancellationToken).Svg.FontFaces;

        Assert.Equal(expected, template.Preview(record, RenderSettings.Default, cached, TestContext.Current.CancellationToken).Svg.FontFaces);
        Assert.Equal(expected, template.Preview(record, RenderSettings.Default, cached, TestContext.Current.CancellationToken).Svg.FontFaces);
    }

    [Theory]
    [InlineData("---\ntheme:\n  fontName: Helvetica\n---\nText\n")]
    [InlineData("Text\n")]
    public void UsesStandardFonts_WhenAStandardFontWritesText(string text)
    {
        var preview = DocumentTemplate.Parse(text).Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current.CancellationToken);

        Assert.True(preview.Svg.UsesStandardFonts);
        Assert.Empty(preview.Svg.FontFaces);
    }

    [Fact]
    public void Preview_GivesTheLayoutReportAndTheChecks_OfTheSameLayout()
    {
        var template = DocumentTemplate.Parse("---\nchecks:\n  - pages: { max: 1 }\n---\nHello\n");

        var preview = template.Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current.CancellationToken);

        Assert.Equal(preview.Svg.Pages.Count, preview.Report.Pages.Count);
        var check = Assert.Single(preview.Checks!.Results);
        Assert.Equal(CheckOutcome.Passed, check.Outcome);
        Assert.Null(DocumentTemplate.Parse("Hello\n").Preview(Record("{}"), RenderSettings.Default, Preview, TestContext.Current.CancellationToken).Checks);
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
