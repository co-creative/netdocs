using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Net.Code.Pdf.Playground;
using Net.Code.Pdf.Templating;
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

    public static IEnumerable<(string, PdfConformance)> SamplesAndConformance()
    {
        var data = new List<(string, PdfConformance)>();
        foreach (var sample in Samples.All)
        {
            data.Add((sample.Name, PdfConformance.None));
        }

        // PDF/A needs embedded fonts: the samples that declare Lato (and JetBrains Mono for code).
        foreach (var name in new[] { "invoice", "typography", "letterhead", "markdown", "helix", "aurora", "maison", "booklet" })
        {
            data.Add((name, PdfConformance.PdfA2B));
            data.Add((name, PdfConformance.PdfA3B));
        }

        return data;
    }

    [Test]
    [MethodDataSource(nameof(SamplesAndConformance))]
    public async Task Render_EverySampleAndRecord_Succeeds(string name, PdfConformance conformance)
    {
        var sample = Samples.Find(name)!;
        var records = JsonDocument.Parse(sample.Data).RootElement.GetArrayLength();

        for (var record = 0; record < records; record++)
        {
            var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, sample.Template, sample.Data, record, conformance);

            await Assert.That(result.Succeeded).IsTrue().Because(result.Error ?? string.Empty);
            await Assert.That(result.RecordCount).IsEqualTo(records);
            await Assert.That(System.Text.Encoding.ASCII.GetString(result.Pdf!, 0, 5)).StartsWith("%PDF-", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task Samples_IncludeTheQuoteInvoiceAndTypography_WithTheirAssets()
    {
        await Assert.That(Samples.All.Select(sample => sample.Name)).IsEquivalentTo(["quote", "invoice", "typography", "letterhead", "markdown", "helix", "aurora", "maison", "booklet", "vandam"], CollectionOrdering.Matching);
        await Assert.That(Samples.FontNames).Contains("Lato-Regular.ttf");
        await Assert.That(Samples.FontNames).Contains("JetBrainsMono-Regular.ttf");
        await Assert.That(Samples.Assets.Keys).DoesNotContain(name => name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase));
        await Assert.That(Samples.Assets.Keys).Contains("mark.svg");
        await Assert.That(Samples.Assets.Keys).Contains("logo.png");
        foreach (var sample in Samples.All)
        {
            await Assert.That(sample.Template + sample.Data).DoesNotContain("\r");
        }
    }

    // The docs open samples with playground/?sample=<name>. The site has no sample folder, so its link check can't see
    // the names: this test checks them against the playground's samples.
    [Test]
    public async Task Docs_PlaygroundSampleLinks_NameAPlaygroundSample()
    {
        var names = Samples.All.Select(sample => sample.Name).ToHashSet(StringComparer.Ordinal);
        var docs = TemplateRenderingIntegrationTests.ExamplePath("..", "docs");
        var links = Directory.EnumerateFiles(docs, "*.md", SearchOption.AllDirectories)
            .SelectMany(file => SampleLink().Matches(File.ReadAllText(file)).Select(match => (Page: Path.GetFileName(file), Sample: match.Groups[1].Value)))
            .ToList();

        await Assert.That(links).IsNotEmpty();
        foreach (var (page, sample) in links)
        {
            await Assert.That(names.Contains(sample)).IsTrue().Because($"{page} links to playground sample '{sample}', which the playground doesn't have.");
        }
    }

    [GeneratedRegex(@"playground/\?sample=([^&#)\s]+)")]
    private static partial Regex SampleLink();

    [Test]
    public async Task Render_StandardFontAsPdfA_ExplainsThatFontsMustBeEmbedded()
    {
        var quote = Samples.Find("quote")!;

        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, quote.Template, quote.Data, 0, PdfConformance.PdfA3B);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Error).Contains("embedded", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_ObjectData_IsOneRecord()
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# Hello {{ name }}", """{ "name": "World" }""", 0, PdfConformance.None);

        await Assert.That(result.Succeeded).IsTrue().Because(result.Error ?? string.Empty);
        await Assert.That(result.RecordCount).IsEqualTo(1);
    }

    [Test]
    [Arguments("[{ \"name\": ")]
    [Arguments("42")]
    [Arguments("[]")]
    [Arguments("[1, 2]")]
    public async Task Render_InvalidData_GivesADataMessage(string data)
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# Hello", data, 0, PdfConformance.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Error).StartsWith("Data:", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_TemplateError_GivesTheLibraryMessageWithTheLine()
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# Hello\n\n{{ missing }}", "[{}]", 0, PdfConformance.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Error).Contains("line 3", StringComparison.Ordinal);
        await Assert.That(result.Error).Contains("missing", StringComparison.Ordinal);
    }

    [Test]
    public async Task Render_RecordIndexOutOfRange_IsClamped()
    {
        var result = PlaygroundRenderer.Render(PlaygroundTestAssets.All, "# {{ n }}", """[{ "n": 1 }, { "n": 2 }]""", 9, PdfConformance.None);

        await Assert.That(result.Succeeded).IsTrue().Because(result.Error ?? string.Empty);
        await Assert.That(result.RecordCount).IsEqualTo(2);
    }

    [Test]
    public async Task Link_Text_RoundTrips()
    {
        const string text = "# Offerte {{ number }}\n\nÉén regel, 🙂 en \"quotes\" & ampersands?=";

        var encoded = PlaygroundLink.Encode(text);

        await Assert.That(encoded).DoesNotContain("+");
        await Assert.That(encoded).DoesNotContain("/");
        await Assert.That(encoded).DoesNotContain("=");
        await Assert.That(PlaygroundLink.TryDecode(encoded, out var decoded)).IsTrue();
        await Assert.That(decoded).IsEqualTo(text);
    }

    [Test]
    public async Task Link_CustomState_RoundTripsThroughTheQuery()
    {
        var link = new PlaygroundLink(Template: "# {{ a }}", Data: """[{ "a": 1 }, { "a": 2 }]""", Record: 2, Conformance: PdfConformance.PdfA3B);

        var parsed = PlaygroundLink.Parse(link.ToQuery());

        await Assert.That(parsed).IsEqualTo(link);
    }

    [Test]
    public async Task Link_Sample_IsNamedNotEncoded()
    {
        var query = new PlaygroundLink(Sample: "invoice", Conformance: PdfConformance.PdfA2B).ToQuery();

        await Assert.That(query).IsEqualTo("?sample=invoice&conformance=pdfa-2b");
        await Assert.That(PlaygroundLink.Parse(query).Sample).IsEqualTo("invoice");
    }

    [Test]
    [Arguments("?sample=nope")]
    [Arguments("?template=%%%not-base64")]
    [Arguments("?record=0&conformance=pdfa-9z")]
    [Arguments("")]
    [Arguments(null)]
    public async Task Link_UnknownOrBadParameters_AreIgnored(string? query)
    {
        await Assert.That(PlaygroundLink.Parse(query)).IsEqualTo(new PlaygroundLink());
    }

    [Test]
    public async Task Preview_FetchesTheTemplatesFontsOnce_AndOnlyThose()
    {
        var fetched = new List<string>();
        var assets = PlaygroundTestAssets.Fetching(fetched);
        var invoice = Samples.Find("invoice")!;

        var first = await PlaygroundRenderer.PreviewAsync(assets, invoice.Template, invoice.Data, 0, PdfConformance.None);
        var again = await PlaygroundRenderer.PreviewAsync(assets, invoice.Template, invoice.Data, 0, PdfConformance.None);

        Assert.Null(first.Error);
        Assert.Null(again.Error);
        await Assert.That(fetched).IsNotEmpty();
        foreach (var name in fetched)
        {
            await Assert.That(name).StartsWith("Lato-", StringComparison.Ordinal);
        }
        await Assert.That(fetched.Count).IsEqualTo(fetched.Distinct().Count());
    }

    [Test]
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

        await Assert.That(first.Error).Contains("Lato-Regular.ttf", StringComparison.Ordinal);
        Assert.NotNull(again.Error);
        await Assert.That(fetched).IsEquivalentTo(["Lato-Regular.ttf"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("../fonts/Lato-Regular.ttf", true)]
    [Arguments("..\\..\\fonts\\Lato-Bold.ttf", true)]
    [Arguments("logo.png", true)]
    [Arguments("assets/unknown.png", false)]
    public async Task Assets_ResolveByFileName(string path, bool found)
    {
        var provider = PlaygroundTestAssets.All;

        await Assert.That(provider.TryOpen(path, out var stream)).IsEqualTo(found);
        stream?.Dispose();
    }

    [Test]
    [MethodDataSource(nameof(SamplesAndConformance))]
    public async Task Preview_EverySampleAndRecord_HasThePdfsPagesAndTextPerPage(string name, PdfConformance conformance)
    {
        var sample = Samples.Find(name)!;
        var records = JsonDocument.Parse(sample.Data).RootElement.GetArrayLength();
        var cache = new SvgFontFaceCache();
        const string SvgImage = "data:image/svg+xml;base64,";

        for (var record = 0; record < records; record++)
        {
            var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, sample.Template, sample.Data, record, conformance, cache);
            var pdf = PlaygroundRenderer.Render(PlaygroundTestAssets.All, sample.Template, sample.Data, record, conformance);

            await Assert.That(preview.Succeeded).IsTrue().Because(preview.Error ?? string.Empty);
            await Assert.That(preview.RecordCount).IsEqualTo(records);
            var svg = preview.Preview!.Svg;
            using var document = PdfDocument.Open(pdf.Pdf!);
            await Assert.That(svg.Pages.Count).IsEqualTo(document.NumberOfPages);
            await Assert.That(preview.Preview.Report.Pages.Count).IsEqualTo(svg.Pages.Count);
            var faces = FaceFamilies().Matches(svg.FontFaces).Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < svg.Pages.Count; i++)
            {
                var page = XDocument.Parse(svg.Pages[i], LoadOptions.PreserveWhitespace);
                var texts = page.Descendants(Svg + "text").ToArray();
                await Assert.That(WithoutWhitespace(TextOf(page))).IsEqualTo(WithoutWhitespace(document.GetPage(i + 1).Text));
                await Assert.That(svg.Pages[i]).DoesNotContain("@font-face", StringComparison.Ordinal);

                // Every face a page names is in the shared faces, or is a standard font's generic family.
                foreach (var family in texts.Select(text => text.Attribute("font-family")!.Value).Distinct())
                {
                    await Assert.That(faces.Contains(family) || family is "serif" or "sans-serif" or "monospace").IsTrue().Because($"{family} on page {i + 1} has no face.");
                }
            }

            await Assert.That(svg.UsesStandardFonts).IsEqualTo(Families(svg).Any(family => family is "serif" or "sans-serif" or "monospace"));
        }

        // The text in drawing order, with the labels of the SVG images (documents of their own, as data URIs).
        static string TextOf(XContainer page) => string.Concat(page.Descendants().Select(element =>
            element.Name == Svg + "text" ? element.Value
            : element.Name == Svg + "image" && element.Attribute("href")!.Value is var href && href.StartsWith(SvgImage, StringComparison.Ordinal)
                ? TextOf(XDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(href[SvgImage.Length..])), LoadOptions.PreserveWhitespace))
                : string.Empty));

        static IEnumerable<string> Families(SvgDocument svg) =>
            svg.Pages.SelectMany(page => XDocument.Parse(page).Descendants(Svg + "text")).Select(text => text.Attribute("font-family")!.Value);
    }

    [Test]
    public async Task Preview_TextsCarryTheirTemplateLineAndDataPaths()
    {
        var sample = Samples.Find("invoice")!;
        var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, sample.Template, sample.Data, 0, PdfConformance.None);

        var texts = XDocument.Parse(preview.Preview!.Svg.Pages[0]).Descendants(Svg + "text").ToArray();
        var customerLine = sample.Template.Split('\n').ToList().FindIndex(line => line.StartsWith("{{ customer.name }}", StringComparison.Ordinal)) + 1;
        var customer = texts.First(text => text.Attribute("data-segments")?.Value.Contains("\"customer.name\"", StringComparison.Ordinal) == true);
        await Assert.That(customer.Attribute("data-line")!.Value).IsEqualTo(customerLine.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Test]
    public async Task Preview_ListsTheLayoutEventsAndCheckResults()
    {
        const string Template = "---\nchecks:\n  - pages: { max: 1 }\n---\n| Name |\n| --- |\n| {{ name }} |\n";

        var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, Template, """[{ "name": "Averyveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryveryverylongname" }]""", 0, PdfConformance.None);

        await Assert.That(preview.Succeeded).IsTrue().Because(preview.Error ?? string.Empty);
        var overflow = await Assert.That(preview.Preview!.Report.Events).HasSingleItem(e => e.Type == LayoutEventType.Overflow);
        await Assert.That(overflow.Page).IsEqualTo(1);
        Assert.NotNull(overflow.Box);
        await Assert.That((await Assert.That(preview.Preview.Checks!.Results).HasSingleItem()).Outcome).IsEqualTo(CheckOutcome.Passed);
    }

    [Test]
    public async Task Preview_TemplateError_GivesTheLibraryMessage()
    {
        var preview = PlaygroundRenderer.Preview(PlaygroundTestAssets.All, ":::columns\n", "[{}]", 0, PdfConformance.None);

        await Assert.That(preview.Succeeded).IsFalse();
        await Assert.That(preview.Error).Contains("line 1", StringComparison.Ordinal);
    }

    [Test]
    public async Task Link_Comments_RoundTripThroughTheQuery_WithASampleAndWithText()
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

            await Assert.That(parsed.Sample).IsEqualTo(link.Sample);
            await Assert.That(parsed.Template).IsEqualTo(link.Template);
            await Assert.That(parsed.Comments!.Count).IsEqualTo(comments.Length);
            for (var i = 0; i < comments.Length; i++)
            {
                await Assert.That(parsed.Comments[i] with { Lines = [], DataPaths = [] }).IsEqualTo(comments[i] with { Lines = [], DataPaths = [] });
                await Assert.That(parsed.Comments[i].Lines).IsEquivalentTo(comments[i].Lines, CollectionOrdering.Matching);
                await Assert.That(parsed.Comments[i].DataPaths).IsEquivalentTo(comments[i].DataPaths, CollectionOrdering.Matching);
            }
        }
    }

    [Test]
    public async Task Link_WithoutComments_HasNoCommentsParameter_AndBadCommentsAreIgnored()
    {
        await Assert.That(new PlaygroundLink(Sample: "invoice", Comments: []).ToQuery()).DoesNotContain("comments=", StringComparison.Ordinal);
        await Assert.That(PlaygroundLink.Parse("?sample=invoice&comments=" + PlaygroundLink.Encode("{\"not\":\"an array\"}")).Comments!).IsEmpty();
        Assert.Null(PlaygroundLink.Parse("?sample=invoice&comments=%%%").Comments);
        await Assert.That(PlaygroundReview.Parse("""[{ "page": 1, "box": { "x": 1, "y": 2, "width": 3, "height": 4 }, "text": "ok" }, { "page": 0 }, 5]""")).HasSingleItem();
    }

    [Test]
    public async Task CopyForAgent_IsAMarkdownListItemPerComment_WithPageLinesPathsAndText()
    {
        PlaygroundComment[] comments =
        [
            new(2, 10, 20, 30, 40, [66, 72], ["items[3].description", "totals[0].amount"], "The total is too close to the table"),
            new(1, 0, 0, 10, 10, [59], ["customer.name"], "Name is cut off\nafter 30 characters"),
        ];

        var markdown = PlaygroundReview.ToMarkdown(comments);

        await Assert.That(markdown).IsEqualTo("- Page 2, template lines 66, 72, data paths `items[3].description`, `totals[0].amount`: The total is too close to the table\n" +
            "- Page 1, template line 59, data path `customer.name`: Name is cut off\n  after 30 characters\n");
        await Assert.That(markdown.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal))).IsEqualTo(2);
    }

    [Test]
    public async Task ReviewJson_HasTheVersionAndTheSameFields()
    {
        PlaygroundComment[] comments = [new(2, 10.123, 20, 30, 40, [66], ["items[3].description"], "Too close")];

        var json = PlaygroundReview.ToReviewJson(comments, "template.md", "invoice", 1);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("reviewVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("template").GetString()).IsEqualTo("template.md");
        await Assert.That(root.GetProperty("sample").GetString()).IsEqualTo("invoice");
        await Assert.That(root.GetProperty("record").GetInt32()).IsEqualTo(1);
        var comment = await Assert.That(root.GetProperty("comments").EnumerateArray().ToArray()).HasSingleItem();
        await Assert.That(comment.GetProperty("page").GetInt32()).IsEqualTo(2);
        await Assert.That(comment.GetProperty("box").GetProperty("x").GetDouble()).IsEqualTo(10.12);
        await Assert.That(comment.GetProperty("lines").EnumerateArray().Select(line => line.GetInt32())).IsEquivalentTo([66], CollectionOrdering.Matching);
        await Assert.That(comment.GetProperty("dataPaths").EnumerateArray().Select(path => path.GetString())).IsEquivalentTo(new string?[] { "items[3].description" }, CollectionOrdering.Matching);
        await Assert.That(comment.GetProperty("text").GetString()).IsEqualTo("Too close");
        await Assert.That(json).DoesNotContain("\r");
        await Assert.That(PlaygroundReview.Parse(root.GetProperty("comments").GetRawText()).Count).IsEqualTo(comments.Length);
    }

    [Test]
    public async Task PreviewScript_ImportsOnlyWhatTheEditorsExport()
    {
        var root = TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Playground", "wwwroot", "js");
        var preview = File.ReadAllText(Path.Combine(root, "preview.js"));
        var editors = File.ReadAllText(Path.Combine(root, "editors.js"));

        var imported = ImportedNames().Match(preview).Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        await Assert.That(imported).IsNotEmpty();
        foreach (var name in imported)
        {
            await Assert.That(editors).Contains($"export function {name}(", StringComparison.Ordinal);
        }
    }

    // The site theme styles every svg as a stroked icon; without a reset the preview's glyphs get an outline.
    [Test]
    public async Task PreviewSheet_ResetsTheThemesIconPaint()
    {
        var css = File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Playground", "wwwroot", "css", "app.css"));

        var rule = SheetRule().Match(css);

        await Assert.That(rule.Success).IsTrue().Because("app.css has no '.page > svg.sheet' rule");
        var body = WithoutWhitespace(rule.Groups[1].Value);
        await Assert.That(body).Contains("stroke:none;", StringComparison.Ordinal);
        await Assert.That(body).Contains("fill:#000;", StringComparison.Ordinal);
        await Assert.That(body).Contains("font-synthesis:none;", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("comment-badge")]
    [Arguments("comment-number")]
    public async Task CommentBadge_DoesNotTakeTheThemesIconStroke(string className)
    {
        var css = File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath("..", "Net.Code.Pdf.Playground", "wwwroot", "css", "app.css"));

        var rule = Regex.Match(css, $@"\.{className}\s*\{{([^}}]*)\}}");

        await Assert.That(rule.Success).IsTrue().Because($"app.css has no '.{className}' rule");
        await Assert.That(WithoutWhitespace(rule.Groups[1].Value)).Contains("stroke:none;", StringComparison.Ordinal);
    }

    private static string WithoutWhitespace(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    [GeneratedRegex("@font-face\\{font-family:\"([^\"]+)\"")]
    private static partial Regex FaceFamilies();

    [GeneratedRegex(@"\.page\s*>\s*svg\.sheet\s*\{([^}]*)\}")]
    private static partial Regex SheetRule();

    [GeneratedRegex("import \\{([^}]*)\\} from \"\\./editors\\.js\"")]
    private static partial Regex ImportedNames();
}
