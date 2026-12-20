using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Net.Code.Pdf.Playground;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Svg;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The browser playground's logic, run on the desktop: every sample renders, bad input gives a message instead of an
/// exception, share links round-trip and assets resolve by file name.
/// </summary>
public sealed partial class PlaygroundTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    public static TheoryData<string, PdfConformance> SamplesAndConformance()
    {
        var data = new TheoryData<string, PdfConformance>();
        foreach (var sample in Samples.All)
        {
            data.Add(sample.Name, PdfConformance.None);
        }

        // PDF/A needs embedded fonts: the samples that declare Lato (and JetBrains Mono for code).
        foreach (var name in new[] { "invoice", "typography", "letterhead", "markdown", "helix", "aurora", "maison" })
        {
            data.Add(name, PdfConformance.PdfA2B);
            data.Add(name, PdfConformance.PdfA3B);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SamplesAndConformance))]
    public void Render_EverySampleAndRecord_Succeeds(string name, PdfConformance conformance)
    {
        var sample = Samples.Find(name)!;
        var records = JsonDocument.Parse(sample.Data).RootElement.GetArrayLength();

        for (var record = 0; record < records; record++)
        {
            var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, sample.Template, sample.Data, record, conformance);

            Assert.True(result.Succeeded, result.Error);
            Assert.Equal(records, result.RecordCount);
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(result.Pdf!, 0, 5), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Samples_IncludeTheQuoteInvoiceAndTypography_WithTheirAssets()
    {
        Assert.Equal(["quote", "invoice", "typography", "letterhead", "markdown", "helix", "aurora", "maison", "vandam"], Samples.All.Select(sample => sample.Name));
        Assert.Contains("Lato-Regular.ttf", Samples.FontNames);
        Assert.Contains("JetBrainsMono-Regular.ttf", Samples.FontNames);
        Assert.DoesNotContain(Samples.Assets.Keys, name => name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("mark.svg", Samples.Assets.Keys);
        Assert.Contains("logo.png", Samples.Assets.Keys);
        Assert.All(Samples.All, sample => Assert.DoesNotContain('\r', sample.Template + sample.Data));
    }

    [Fact]
    public void Render_StandardFontAsPdfA_ExplainsThatFontsMustBeEmbedded()
    {
        var quote = Samples.Find("quote")!;

        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, quote.Template, quote.Data, 0, PdfConformance.PdfA3B);

        Assert.False(result.Succeeded);
        Assert.Contains("embedded", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ObjectData_IsOneRecord()
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# Hello {{ name }}", """{ "name": "World" }""", 0, PdfConformance.None);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(1, result.RecordCount);
    }

    [Theory]
    [InlineData("[{ \"name\": ")]
    [InlineData("42")]
    [InlineData("[]")]
    [InlineData("[1, 2]")]
    public void Render_InvalidData_GivesADataMessage(string data)
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# Hello", data, 0, PdfConformance.None);

        Assert.False(result.Succeeded);
        Assert.StartsWith("Data:", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_TemplateError_GivesTheLibraryMessageWithTheLine()
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# Hello\n\n{{ missing }}", "[{}]", 0, PdfConformance.None);

        Assert.False(result.Succeeded);
        Assert.Contains("line 3", result.Error, StringComparison.Ordinal);
        Assert.Contains("missing", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_RecordIndexOutOfRange_IsClamped()
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# {{ n }}", """[{ "n": 1 }, { "n": 2 }]""", 9, PdfConformance.None);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(2, result.RecordCount);
    }

    [Fact]
    public void Link_Text_RoundTrips()
    {
        const string text = "# Offerte {{ number }}\n\nÉén regel, 🙂 en \"quotes\" & ampersands?=";

        var encoded = PlaygroundLink.Encode(text);

        Assert.DoesNotContain('+', encoded);
        Assert.DoesNotContain('/', encoded);
        Assert.DoesNotContain('=', encoded);
        Assert.True(PlaygroundLink.TryDecode(encoded, out var decoded));
        Assert.Equal(text, decoded);
    }

    [Fact]
    public void Link_CustomState_RoundTripsThroughTheQuery()
    {
        var link = new PlaygroundLink(Template: "# {{ a }}", Data: """[{ "a": 1 }, { "a": 2 }]""", Record: 2, Conformance: PdfConformance.PdfA3B);

        var parsed = PlaygroundLink.Parse(link.ToQuery());

        Assert.Equal(link, parsed);
    }

    [Fact]
    public void Link_Sample_IsNamedNotEncoded()
    {
        var query = new PlaygroundLink(Sample: "invoice", Conformance: PdfConformance.PdfA2B).ToQuery();

        Assert.Equal("?sample=invoice&conformance=pdfa-2b", query);
        Assert.Equal("invoice", PlaygroundLink.Parse(query).Sample);
    }

    [Theory]
    [InlineData("?sample=nope")]
    [InlineData("?template=%%%not-base64")]
    [InlineData("?record=0&conformance=pdfa-9z")]
    [InlineData("")]
    [InlineData(null)]
    public void Link_UnknownOrBadParameters_AreIgnored(string? query)
    {
        Assert.Equal(new PlaygroundLink(), PlaygroundLink.Parse(query));
    }

    [Fact]
    public async Task Preview_FetchesTheTemplatesFontsOnce_AndOnlyThose()
    {
        var fetched = new List<string>();
        var assets = PlaygroundTestAssets.Fetching(fetched);
        var invoice = Samples.Find("invoice")!;

        var first = await PlaygroundRenderer.PreviewAsync(assets, invoice.Template, invoice.Data, 0, PdfConformance.None);
        var again = await PlaygroundRenderer.PreviewAsync(assets, invoice.Template, invoice.Data, 0, PdfConformance.None);

        Assert.Null(first.Error);
        Assert.Null(again.Error);
        Assert.NotEmpty(fetched);
        Assert.All(fetched, name => Assert.StartsWith("Lato-", name, StringComparison.Ordinal));
        Assert.Equal(fetched.Distinct().Count(), fetched.Count);
    }

    [Fact]
    public async Task Preview_AFontThatCantBeFetched_IsReportedMissing_AndNotAskedForAgain()
    {
        var fetched = new List<string>();
        var assets = new PlaygroundAssets(
            Samples.Assets,
            ["Lato-Regular.ttf"],
            (name, _) =>
            {
                fetched.Add(name);
                return Task.FromException<byte[]>(new HttpRequestException("offline"));
            });
        const string Template = "---\nfonts:\n  Lato:\n    regular: Lato-Regular.ttf\ntheme:\n  fontName: Lato\n---\n# Hello\n";

        var first = await PlaygroundRenderer.PreviewAsync(assets, Template, "[{}]", 0, PdfConformance.None);
        var again = await PlaygroundRenderer.PreviewAsync(assets, Template, "[{}]", 0, PdfConformance.None);

        Assert.Contains("Lato-Regular.ttf", first.Error, StringComparison.Ordinal);
        Assert.NotNull(again.Error);
        Assert.Equal(["Lato-Regular.ttf"], fetched);
    }

    [Theory]
    [InlineData("../fonts/Lato-Regular.ttf", true)]
    [InlineData("..\\..\\fonts\\Lato-Bold.ttf", true)]
    [InlineData("logo.png", true)]
    [InlineData("assets/unknown.png", false)]
    public void Assets_ResolveByFileName(string path, bool found)
    {
        var provider = PlaygroundTestAssets.All;

        Assert.Equal(found, provider.TryOpen(path, out var stream));
        stream?.Dispose();
    }

    [Theory]
    [MemberData(nameof(SamplesAndConformance))]
    public void Preview_EverySampleAndRecord_HasThePdfsPagesAndTextPerPage(string name, PdfConformance conformance)
    {
        var sample = Samples.Find(name)!;
        var records = JsonDocument.Parse(sample.Data).RootElement.GetArrayLength();
        var cache = new SvgFontFaceCache();

        for (var record = 0; record < records; record++)
        {
            var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, sample.Template, sample.Data, record, conformance, cache);
            var pdf = PlaygroundRenderer.Render(PlaygroundTestAssets.All, sample.Template, sample.Data, record, conformance);

            Assert.True(preview.Succeeded, preview.Error);
            Assert.Equal(records, preview.RecordCount);
            var svg = preview.Preview!.Svg;
            using var document = PdfDocument.Open(pdf.Pdf!);
            Assert.Equal(document.NumberOfPages, svg.Pages.Count);
            Assert.Equal(svg.Pages.Count, preview.Preview.Report.Pages.Count);
            var faces = FaceFamilies().Matches(svg.FontFaces).Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < svg.Pages.Count; i++)
            {
                var page = XDocument.Parse(svg.Pages[i], LoadOptions.PreserveWhitespace);
                var texts = page.Descendants(Svg + "text").ToArray();
                Assert.Equal(WithoutWhitespace(document.GetPage(i + 1).Text), WithoutWhitespace(string.Concat(texts.Select(text => text.Value))));
                Assert.DoesNotContain("@font-face", svg.Pages[i], StringComparison.Ordinal);

                // Every face a page names is in the shared faces, or is a standard font's generic family.
                foreach (var family in texts.Select(text => text.Attribute("font-family")!.Value).Distinct())
                {
                    Assert.True(faces.Contains(family) || family is "serif" or "sans-serif" or "monospace", $"{family} on page {i + 1} has no face.");
                }
            }

            Assert.Equal(Families(svg).Any(family => family is "serif" or "sans-serif" or "monospace"), svg.UsesStandardFonts);
        }

        static IEnumerable<string> Families(SvgDocument svg) =>
            svg.Pages.SelectMany(page => XDocument.Parse(page).Descendants(Svg + "text")).Select(text => text.Attribute("font-family")!.Value);
    }

    [Fact]
    public void Preview_TextsCarryTheirTemplateLineAndDataPaths()
    {
        var sample = Samples.Find("invoice")!;
        var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, sample.Template, sample.Data, 0, PdfConformance.None);

        var texts = XDocument.Parse(preview.Preview!.Svg.Pages[0]).Descendants(Svg + "text").ToArray();
        var customerLine = sample.Template.Split('\n').ToList().FindIndex(line => line.StartsWith("{{ customer.name }}", StringComparison.Ordinal)) + 1;
        var customer = texts.First(text => text.Attribute("data-segments")?.Value.Contains("\"customer.name\"", StringComparison.Ordinal) == true);
        Assert.Equal(customerLine.ToString(System.Globalization.CultureInfo.InvariantCulture), customer.Attribute("data-line")!.Value);
    }

    [Fact]
    public void Preview_ListsTheLayoutEventsAndCheckResults()
    {
        const string Template = "---\nchecks:\n  - pages: { max: 1 }\n---\n| Name |\n| --- |\n| {{ name }} |\n";

        var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, Template, """[{ "name": "Averyveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryverylongname" }]""", 0, PdfConformance.None);

        Assert.True(preview.Succeeded, preview.Error);
        var overflow = Assert.Single(preview.Preview!.Report.Events, e => e.Type == LayoutEventType.Overflow);
        Assert.Equal(1, overflow.Page);
        Assert.NotNull(overflow.Box);
        Assert.Equal(CheckOutcome.Passed, Assert.Single(preview.Preview.Checks!.Results).Outcome);
    }

    [Fact]
    public void Preview_TemplateError_GivesTheLibraryMessage()
    {
        var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, ":::columns\n", "[{}]", 0, PdfConformance.None);

        Assert.False(preview.Succeeded);
        Assert.Contains("line 1", preview.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Link_Comments_RoundTripThroughTheQuery_WithASampleAndWithText()
    {
        PlaygroundComment[] comments =
        [
            new(2, 56.7, 120.25, 300, 40.5, [66], ["items[3].description", "items[3].amount"], "Total \"too close\" to the table\nsecond line"),
            new(1, 0, 0, 10, 10, [], [], "Logo 🙂"),
        ];

        foreach (var link in new[]
        {
            new PlaygroundLink(Sample: "invoice", Comments: comments),
            new PlaygroundLink(Template: "# {{ a }}", Data: """[{ "a": 1 }]""", Comments: comments),
        })
        {
            var parsed = PlaygroundLink.Parse(link.ToQuery());

            Assert.Equal(link.Sample, parsed.Sample);
            Assert.Equal(link.Template, parsed.Template);
            Assert.Equal(comments.Length, parsed.Comments!.Count);
            for (var i = 0; i < comments.Length; i++)
            {
                Assert.Equal(comments[i] with { Lines = [], DataPaths = [] }, parsed.Comments[i] with { Lines = [], DataPaths = [] });
                Assert.Equal(comments[i].Lines, parsed.Comments[i].Lines);
                Assert.Equal(comments[i].DataPaths, parsed.Comments[i].DataPaths);
            }
        }
    }

    [Fact]
    public void Link_WithoutComments_HasNoCommentsParameter_AndBadCommentsAreIgnored()
    {
        Assert.DoesNotContain("comments=", new PlaygroundLink(Sample: "invoice", Comments: []).ToQuery(), StringComparison.Ordinal);
        Assert.Empty(PlaygroundLink.Parse("?sample=invoice&comments=" + PlaygroundLink.Encode("{\"not\":\"an array\"}")).Comments!);
        Assert.Null(PlaygroundLink.Parse("?sample=invoice&comments=%%%").Comments);
        Assert.Single(PlaygroundReview.Parse("""[{ "page": 1, "box": { "x": 1, "y": 2, "width": 3, "height": 4 }, "text": "ok" }, { "page": 0 }, 5]"""));
    }

    [Fact]
    public void CopyForAgent_IsAMarkdownListItemPerComment_WithPageLinesPathsAndText()
    {
        PlaygroundComment[] comments =
        [
            new(2, 10, 20, 30, 40, [66, 72], ["items[3].description", "totals[0].amount"], "The total is too close to the table"),
            new(1, 0, 0, 10, 10, [59], ["customer.name"], "Name is cut off\nafter 30 characters"),
        ];

        var markdown = PlaygroundReview.ToMarkdown(comments);

        Assert.Equal(
            "- Page 2, template lines 66, 72, data paths `items[3].description`, `totals[0].amount`: The total is too close to the table\n" +
            "- Page 1, template line 59, data path `customer.name`: Name is cut off\n  after 30 characters\n",
            markdown);
        Assert.Equal(2, markdown.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal)));
    }

    [Fact]
    public void ReviewJson_HasTheVersionAndTheSameFields()
    {
        PlaygroundComment[] comments = [new(2, 10.123, 20, 30, 40, [66], ["items[3].description"], "Too close")];

        var json = PlaygroundReview.ToReviewJson(comments, "template.md", "invoice", 1);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("reviewVersion").GetInt32());
        Assert.Equal("template.md", root.GetProperty("template").GetString());
        Assert.Equal("invoice", root.GetProperty("sample").GetString());
        Assert.Equal(1, root.GetProperty("record").GetInt32());
        var comment = Assert.Single(root.GetProperty("comments").EnumerateArray().ToArray());
        Assert.Equal(2, comment.GetProperty("page").GetInt32());
        Assert.Equal(10.12, comment.GetProperty("box").GetProperty("x").GetDouble());
        Assert.Equal([66], comment.GetProperty("lines").EnumerateArray().Select(line => line.GetInt32()));
        Assert.Equal(["items[3].description"], comment.GetProperty("dataPaths").EnumerateArray().Select(path => path.GetString()));
        Assert.Equal("Too close", comment.GetProperty("text").GetString());
        Assert.DoesNotContain('\r', json);
        Assert.Equal(comments.Length, PlaygroundReview.Parse(root.GetProperty("comments").GetRawText()).Count);
    }

    [Fact]
    public void PreviewScript_ImportsOnlyWhatTheEditorsExport()
    {
        var root = TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Playground", "wwwroot", "js");
        var preview = File.ReadAllText(Path.Combine(root, "preview.js"));
        var editors = File.ReadAllText(Path.Combine(root, "editors.js"));

        var imported = ImportedNames().Match(preview).Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        Assert.NotEmpty(imported);
        Assert.All(imported, name => Assert.Contains($"export function {name}(", editors, StringComparison.Ordinal));
    }

    // The site theme styles every svg as a stroked icon; without a reset the preview's glyphs get an outline.
    [Fact]
    public void PreviewSheet_ResetsTheThemesIconPaint()
    {
        var css = File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Playground", "wwwroot", "css", "app.css"));

        var rule = SheetRule().Match(css);

        Assert.True(rule.Success, "app.css has no '.page > svg.sheet' rule");
        var body = WithoutWhitespace(rule.Groups[1].Value);
        Assert.Contains("stroke:none;", body, StringComparison.Ordinal);
        Assert.Contains("fill:#000;", body, StringComparison.Ordinal);
        Assert.Contains("font-synthesis:none;", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("comment-badge")]
    [InlineData("comment-number")]
    public void CommentBadge_DoesNotTakeTheThemesIconStroke(string className)
    {
        var css = File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Playground", "wwwroot", "css", "app.css"));

        var rule = Regex.Match(css, $@"\.{className}\s*\{{([^}}]*)\}}");

        Assert.True(rule.Success, $"app.css has no '.{className}' rule");
        Assert.Contains("stroke:none;", WithoutWhitespace(rule.Groups[1].Value), StringComparison.Ordinal);
    }

    private static string WithoutWhitespace(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    [GeneratedRegex("@font-face\\{font-family:\"([^\"]+)\"")]
    private static partial Regex FaceFamilies();

    [GeneratedRegex(@"\.page\s*>\s*svg\.sheet\s*\{([^}]*)\}")]
    private static partial Regex SheetRule();

    [GeneratedRegex("import \\{([^}]*)\\} from \"\\./editors\\.js\"")]
    private static partial Regex ImportedNames();
}
