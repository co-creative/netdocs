using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;
using Net.Code.Pdf.Templating.Rendering.Fonts.TrueType;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

/// <summary>SVG pages from the layout (openspec page-snapshots, "SVG pages").</summary>
public sealed partial class SvgPageTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    public static IEnumerable<(string, string, string)> Examples() =>
    [
        ("invoices", "invoice.md", "invoices.batch.json"),
        ("letterhead", "letterhead.md", "letter.json"),
        ("markdown", "release-note.md", "release.json"),
        ("typography", "typography-lato.md", "sample.json"),
        ("typography", "typography-helvetica.md", "sample.json"),
        ("typography", "typography-times.md", "sample.json"),
        ("typography", "typography-courier.md", "sample.json"),
    ];

    [Test]
    [MethodDataSource(nameof(Examples))]
    public async Task Examples_EveryPageHasThePdfPagesText_AndIsSelfContainedAndDeterministic(string example, string templateFile, string dataFile)
    {
        var template = LoadExample(example, templateFile);
        foreach (var record in Records(example, dataFile))
        {
            var pages = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);
            var again = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);
            await Assert.That(again).IsEquivalentTo(pages, CollectionOrdering.Matching);

            using var pdf = PdfDocument.Open(template.Render(record));
            await Assert.That(pages.Count).IsEqualTo(pdf.NumberOfPages);
            for (var i = 0; i < pages.Count; i++)
            {
                var svg = XDocument.Parse(pages[i], LoadOptions.PreserveWhitespace);
                var text = string.Concat(svg.Descendants(Svg + "text").Select(element => element.Value));
                await Assert.That(WithoutWhitespace(text)).IsEqualTo(WithoutWhitespace(pdf.GetPage(i + 1).Text));
                await AssertSelfContained(pages[i]);
                await Assert.That(pages[i]).DoesNotContain("\r");
            }
        }
    }

    // The examples' approved snapshots (tools/snapshot-examples.sh, which CI runs): a rendering change fails here
    // first; review it with 'template snapshot' and approve it with --approve.
    // The invoice (nl-BE) and release note (en-GB) examples format with ICU culture data, which can differ between ICU
    // versions: only CI (tools/snapshot-examples.sh) compares those, not every machine that runs the tests.
    public static IEnumerable<(string, string, string, string, string?)> ApprovedSnapshots() =>
    [
        ("letterhead", "letterhead.md", "letter.json", "", null),
        ("typography", "typography-lato.md", "sample.json", "lato", null),
        ("typography", "typography-helvetica.md", "sample.json", "helvetica", null),
        ("typography", "typography-times.md", "sample.json", "times", null),
        ("typography", "typography-courier.md", "sample.json", "courier", null),
    ];

    [Test]
    [MethodDataSource(nameof(ApprovedSnapshots))]
    public async Task Examples_MatchTheirApprovedSnapshots(string example, string templateFile, string dataFile, string folder, string? nameField)
    {
        var template = LoadExample(example, templateFile);
        var approved = TemplateRenderingIntegrationTests.ExamplePath(example, "snapshots", folder);
        var expectedFiles = new List<string>();
        foreach (var record in Records(example, dataFile))
        {
            var name = nameField is null ? Path.GetFileNameWithoutExtension(templateFile) : record.GetProperty(nameField).GetString()!;
            var pages = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);
            for (var i = 0; i < pages.Count; i++)
            {
                var file = $"{name}.page-{i + 1}.svg";
                expectedFiles.Add(file);
                await Assert.That(Encoding.UTF8.GetBytes(pages[i]).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(approved, file)))).IsTrue().Because($"{file} differs from its approved snapshot in {approved}.");
            }
        }

        var approvedFiles = Directory.GetFiles(approved, "*.svg").Select(path => Path.GetFileName(path)).Where(file => !file.EndsWith(".received.svg", StringComparison.Ordinal));
        await Assert.That(approvedFiles.Order(StringComparer.Ordinal)).IsEquivalentTo(expectedFiles.Order(StringComparer.Ordinal), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Page_HasThePageSizeInPoints_AndTextAtItsBaselineWithItsWidth()
    {
        var template = DocumentTemplate.Parse("Hello {{ name }}\n");

        var page = await Assert.That(await template.RenderSvgPagesAsync(new { name = "World" }, cancellationToken: TestContext.Current!.Execution.CancellationToken)).HasSingleItem();

        var svg = XDocument.Parse(page).Root!;
        await Assert.That(svg.Attribute("width")!.Value).IsEqualTo("595.28");
        await Assert.That(svg.Attribute("height")!.Value).IsEqualTo("841.89");
        await Assert.That(svg.Attribute("viewBox")!.Value).IsEqualTo("0 0 595.28 841.89");
        var text = svg.Descendants(Svg + "text").First();
        await Assert.That(text.Value).IsEqualTo("Hello World");
        await Assert.That(text.Attribute("lengthAdjust")!.Value).IsEqualTo("spacingAndGlyphs");
        await Assert.That(double.Parse(text.Attribute("textLength")!.Value, CultureInfo.InvariantCulture) > 0).IsTrue();
    }

    [Test]
    [Arguments("Helvetica", "sans-serif")]
    [Arguments("Times", "serif")]
    [Arguments("Courier", "monospace")]
    public async Task StandardFonts_AreGenericFamilies_WithoutFontData(string font, string family)
    {
        var template = DocumentTemplate.Parse($"---\ntheme:\n  fontName: {font}\n---\nplain **bold** *italic*\n");

        var page = await Assert.That(await template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken)).HasSingleItem();

        await Assert.That(page).DoesNotContain("@font-face", StringComparison.Ordinal);
        var texts = XDocument.Parse(page).Descendants(Svg + "text").ToArray();
        foreach (var text in texts)
        {
            await Assert.That(text.Attribute("font-family")!.Value).IsEqualTo(family);
        }
        await Assert.That(texts).Contains(text => text.Value == "bold" && text.Attribute("font-weight")?.Value == "bold");
        await Assert.That(texts).Contains(text => text.Value == "italic" && text.Attribute("font-style")?.Value == "italic");
    }

    [Test]
    public async Task DeclaredFonts_AreEmbeddedAsSubsetsThatMapEveryCharacterOfThePage()
    {
        var template = LoadExample("letterhead", "letterhead.md");
        var record = Records("letterhead", "letter.json")[0];

        var page = (await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken))[0];

        var original = TrueTypeFile.Parse(File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf")));
        var faces = FontFaces().Matches(page).Select(match => (Family: match.Groups[1].Value, Data: Convert.FromBase64String(match.Groups[2].Value))).ToArray();
        await Assert.That(faces).IsNotEmpty();
        var svg = XDocument.Parse(page, LoadOptions.PreserveWhitespace);
        foreach (var (family, data) in faces)
        {
            // A subset with a cmap, far smaller than the font, with a glyph for every character written in it.
            var subset = TrueTypeFile.Parse(data);
            await Assert.That(data.Length < original.Data.Length / 4).IsTrue();
            var written = string.Concat(svg.Descendants(Svg + "text").Where(text => text.Attribute("font-family")!.Value == family).Select(text => text.Value));
            await Assert.That(written).IsNotEmpty();
            foreach (var rune in written.EnumerateRunes())
            {
                await Assert.That(subset.GetGlyphId(rune.Value)).IsNotEqualTo(0);
            }
        }

        // The regular face keeps the advance widths of the font.
        var regular = TrueTypeFile.Parse(faces[0].Data);
        foreach (var c in "Dear")
        {
            await Assert.That(regular.GetAdvanceWidth(regular.GetGlyphId(c))).IsEqualTo(original.GetAdvanceWidth(original.GetGlyphId(c)));
        }
    }

    [Test]
    public async Task WebFontSubsetter_SameCodePointsInAnotherOrder_GivesTheSameBytes()
    {
        var font = TrueTypeFile.Parse(File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf")));

        var first = WebFontSubsetter.Subset(font, "Hello é€".EnumerateRunes().Select(rune => rune.Value), "f1");
        var second = WebFontSubsetter.Subset(font, "€é olleH".EnumerateRunes().Select(rune => rune.Value), "f1");

        await Assert.That(second).IsEquivalentTo(first, CollectionOrdering.Matching);
        var subset = TrueTypeFile.Parse(first);
        await Assert.That(subset.GetGlyphId('Z')).IsEqualTo(0);
        await Assert.That(subset.GetGlyphId('€')).IsNotEqualTo(0);
    }

    [Test]
    public async Task WebFontSubsetter_CompositeGlyphs_KeepTheirRenumberedComponents()
    {
        var font = TrueTypeFile.Parse(File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf")));
        var composites = "éèêëàçñöüÉ".Where(c => font.GetComponents(font.GetGlyphId(c)).Count != 0).ToArray();
        await Assert.That(composites).IsNotEmpty();

        var subset = TrueTypeFile.Parse(WebFontSubsetter.Subset(font, composites.Select(c => (int)c), "f1"));

        foreach (var c in composites)
        {
            var original = font.GetComponents(font.GetGlyphId(c));
            var renumbered = subset.GetComponents(subset.GetGlyphId(c));
            await Assert.That(renumbered.Count).IsEqualTo(original.Count);
            for (var i = 0; i < original.Count; i++)
            {
                await Assert.That(subset.GetAdvanceWidth(renumbered[i])).IsEqualTo(font.GetAdvanceWidth(original[i]));
                await Assert.That(subset.GetGlyph(renumbered[i]).Length != 0).IsEqualTo(font.GetGlyph(original[i]).Length != 0);
            }
        }
    }

    [Test]
    public async Task Numbers_AreInvariant_WhateverTheCurrentCulture()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.single.json")[0];
        var expected = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken);

        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            await Assert.That(await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        await Assert.That(expected[0]).DoesNotMatch(NegativeZero());
    }

    [Test]
    public async Task Links_AreAnchorsOverTheirArea()
    {
        var template = DocumentTemplate.Parse("See [the site](https://example.com/a?b=1&c=2).\n");

        var page = await Assert.That(await template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken)).HasSingleItem();

        var link = await Assert.That(XDocument.Parse(page).Descendants(Svg + "a")).HasSingleItem();
        await Assert.That(link.Attribute("href")!.Value).IsEqualTo("https://example.com/a?b=1&c=2");
        await Assert.That(link.Elements(Svg + "rect")).HasSingleItem();
    }

    [Test]
    public async Task SvgImages_AreWrittenFromTheSupportedElementsOnly()
    {
        const string Logo = """
            <svg xmlns="http://www.w3.org/2000/svg" width="40" height="20" viewBox="0 0 40 20" onload="alert(1)">
              <defs><linearGradient id="g"><stop offset="0" stop-color="#f00"/><stop offset="1" stop-color="#00f"/></linearGradient></defs>
              <rect width="40" height="20" fill="url(#g)" onclick="alert(2)"/>
              <circle cx="10" cy="10" r="5" fill="#0f0" data-evil="x" style="stroke:#000"/>
            </svg>
            """;
        var template = DocumentTemplate.Parse(
            ":::image path=\"logo.svg\" width=4\n:::\n",
            new TemplateOptions { Assets = new InMemoryAssetProvider([new("logo.svg", Encoding.UTF8.GetBytes(Logo))]) });

        var page = await Assert.That(await template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken)).HasSingleItem();

        var image = await Assert.That(XDocument.Parse(page).Descendants(Svg + "image")).HasSingleItem();
        await Assert.That(image.Attribute("preserveAspectRatio")!.Value).IsEqualTo("none");
        var href = image.Attribute("href")!.Value;
        await Assert.That(href).StartsWith("data:image/svg+xml;base64,", StringComparison.Ordinal);
        var drawing = Encoding.UTF8.GetString(Convert.FromBase64String(href["data:image/svg+xml;base64,".Length..]));
        XDocument.Parse(drawing);
        await Assert.That(drawing).DoesNotContain("alert", StringComparison.Ordinal);
        await Assert.That(drawing).DoesNotContain("evil", StringComparison.Ordinal);
        await Assert.That(drawing).Contains("fill=\"url(#g)\"", StringComparison.Ordinal);
        await Assert.That(drawing).Contains("stroke=\"#000\"", StringComparison.Ordinal);
    }

    [Test]
    public async Task PngImages_AreDataUris()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.single.json")[0];

        var page = (await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current!.Execution.CancellationToken))[0];

        var image = await Assert.That(XDocument.Parse(page).Descendants(Svg + "image")).HasSingleItem();
        await Assert.That(image.Attribute("href")!.Value).StartsWith("data:image/png;base64,", StringComparison.Ordinal);
    }

    [Test]
    public async Task BadRecord_FailsTheTaskWithATemplateError()
    {
        var template = DocumentTemplate.Parse("Hello {{ missing }}\n");

        var error = await Assert.ThrowsExactlyAsync<DocumentTemplateException>(() => template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current!.Execution.CancellationToken));

        await Assert.That(error!.Line).IsEqualTo(1);
    }

    private static async Task AssertSelfContained(string page)
    {
        foreach (Match match in References().Matches(page))
        {
            await Assert.That(match.Groups[1].Value).StartsWith("data:", StringComparison.Ordinal);
        }

        var anchors = XDocument.Parse(page).Descendants(Svg + "a").Select(a => a.Attribute("href")!.Value);
        foreach (var href in anchors)
        {
            await Assert.That(href).Matches("^(https?:|mailto:)");
        }
    }

    private static string WithoutWhitespace(string text) =>
        string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '\u00ad'));

    private static DocumentTemplate LoadExample(string example, string templateFile) =>
        DocumentTemplate.Load(
            TemplateRenderingIntegrationTests.ExamplePath(example, "templates", templateFile),
            new TemplateOptions
            {
                Assets = new DirectoryAssetProvider(
                    TemplateRenderingIntegrationTests.ExamplePath(),
                    TemplateRenderingIntegrationTests.ExamplePath(example, "templates"))
            });

    private static List<JsonElement> Records(string example, string dataFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(TemplateRenderingIntegrationTests.ExamplePath(example, "data", dataFile)));
        return document.RootElement.EnumerateArray().Select(record => record.Clone()).ToList();
    }

    // Every reference except links: image hrefs and CSS url(...).
    [GeneratedRegex("(?:<image[^>]* href=\"|url\\()([^\")]*)")]
    private static partial Regex References();

    [GeneratedRegex("@font-face\\{font-family:\"([^\"]+)\";src:url\\(data:font/ttf;base64,([^)]+)\\)")]
    private static partial Regex FontFaces();

    [GeneratedRegex("=\"-0\"|[ ,]-0[ \"]")]
    private static partial Regex NegativeZero();
}
