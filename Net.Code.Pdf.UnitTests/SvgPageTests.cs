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

    public static TheoryData<string, string, string> Examples => new()
    {
        { "invoices", "invoice.md", "invoices.batch.json" },
        { "letterhead", "letterhead.md", "letter.json" },
        { "markdown", "release-note.md", "release.json" },
        { "typography", "typography-lato.md", "sample.json" },
        { "typography", "typography-helvetica.md", "sample.json" },
        { "typography", "typography-times.md", "sample.json" },
        { "typography", "typography-courier.md", "sample.json" },
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public async Task Examples_EveryPageHasThePdfPagesText_AndIsSelfContainedAndDeterministic(string example, string templateFile, string dataFile)
    {
        var template = LoadExample(example, templateFile);
        foreach (var record in Records(example, dataFile))
        {
            var pages = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken);
            var again = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(pages, again);

            using var pdf = PdfDocument.Open(template.Render(record));
            Assert.Equal(pdf.NumberOfPages, pages.Count);
            for (var i = 0; i < pages.Count; i++)
            {
                var svg = XDocument.Parse(pages[i], LoadOptions.PreserveWhitespace);
                var text = string.Concat(svg.Descendants(Svg + "text").Select(element => element.Value));
                Assert.Equal(WithoutWhitespace(pdf.GetPage(i + 1).Text), WithoutWhitespace(text));
                AssertSelfContained(pages[i]);
                Assert.DoesNotContain('\r', pages[i]);
            }
        }
    }

    // The examples' approved snapshots (tools/snapshot-examples.sh, which CI runs): a rendering change fails here
    // first; review it with 'template snapshot' and approve it with --approve.
    // The invoice (nl-BE) and release note (en-GB) examples format with ICU culture data, which can differ between ICU
    // versions: only CI (tools/snapshot-examples.sh) compares those, not every machine that runs the tests.
    public static TheoryData<string, string, string, string, string?> ApprovedSnapshots => new()
    {
        { "letterhead", "letterhead.md", "letter.json", "", null },
        { "typography", "typography-lato.md", "sample.json", "lato", null },
        { "typography", "typography-helvetica.md", "sample.json", "helvetica", null },
        { "typography", "typography-times.md", "sample.json", "times", null },
        { "typography", "typography-courier.md", "sample.json", "courier", null },
    };

    [Theory]
    [MemberData(nameof(ApprovedSnapshots))]
    public async Task Examples_MatchTheirApprovedSnapshots(string example, string templateFile, string dataFile, string folder, string? nameField)
    {
        var template = LoadExample(example, templateFile);
        var approved = TemplateRenderingIntegrationTests.ExamplePath(example, "snapshots", folder);
        var expectedFiles = new List<string>();
        foreach (var record in Records(example, dataFile))
        {
            var name = nameField is null ? Path.GetFileNameWithoutExtension(templateFile) : record.GetProperty(nameField).GetString()!;
            var pages = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken);
            for (var i = 0; i < pages.Count; i++)
            {
                var file = $"{name}.page-{i + 1}.svg";
                expectedFiles.Add(file);
                Assert.True(
                    Encoding.UTF8.GetBytes(pages[i]).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(approved, file))),
                    $"{file} differs from its approved snapshot in {approved}.");
            }
        }

        var approvedFiles = Directory.GetFiles(approved, "*.svg").Select(Path.GetFileName).Where(file => !file!.EndsWith(".received.svg", StringComparison.Ordinal));
        Assert.Equal(expectedFiles.Order(StringComparer.Ordinal), approvedFiles.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Page_HasThePageSizeInPoints_AndTextAtItsBaselineWithItsWidth()
    {
        var template = DocumentTemplate.Parse("Hello {{ name }}\n");

        var page = Assert.Single(await template.RenderSvgPagesAsync(new { name = "World" }, cancellationToken: TestContext.Current.CancellationToken));

        var svg = XDocument.Parse(page).Root!;
        Assert.Equal("595.28", svg.Attribute("width")!.Value);
        Assert.Equal("841.89", svg.Attribute("height")!.Value);
        Assert.Equal("0 0 595.28 841.89", svg.Attribute("viewBox")!.Value);
        var text = svg.Descendants(Svg + "text").First();
        Assert.Equal("Hello World", text.Value);
        Assert.Equal("spacingAndGlyphs", text.Attribute("lengthAdjust")!.Value);
        Assert.True(double.Parse(text.Attribute("textLength")!.Value, CultureInfo.InvariantCulture) > 0);
    }

    [Theory]
    [InlineData("Helvetica", "sans-serif")]
    [InlineData("Times", "serif")]
    [InlineData("Courier", "monospace")]
    public async Task StandardFonts_AreGenericFamilies_WithoutFontData(string font, string family)
    {
        var template = DocumentTemplate.Parse($"---\ntheme:\n  fontName: {font}\n---\nplain **bold** *italic*\n");

        var page = Assert.Single(await template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.DoesNotContain("@font-face", page, StringComparison.Ordinal);
        var texts = XDocument.Parse(page).Descendants(Svg + "text").ToArray();
        Assert.All(texts, text => Assert.Equal(family, text.Attribute("font-family")!.Value));
        Assert.Contains(texts, text => text.Value == "bold" && text.Attribute("font-weight")?.Value == "bold");
        Assert.Contains(texts, text => text.Value == "italic" && text.Attribute("font-style")?.Value == "italic");
    }

    [Fact]
    public async Task DeclaredFonts_AreEmbeddedAsSubsetsThatMapEveryCharacterOfThePage()
    {
        var template = LoadExample("letterhead", "letterhead.md");
        var record = Records("letterhead", "letter.json")[0];

        var page = (await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken))[0];

        var original = TrueTypeFile.Parse(File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf")));
        var faces = FontFaces().Matches(page).Select(match => (Family: match.Groups[1].Value, Data: Convert.FromBase64String(match.Groups[2].Value))).ToArray();
        Assert.NotEmpty(faces);
        var svg = XDocument.Parse(page, LoadOptions.PreserveWhitespace);
        foreach (var (family, data) in faces)
        {
            // A subset with a cmap, far smaller than the font, with a glyph for every character written in it.
            var subset = TrueTypeFile.Parse(data);
            Assert.True(data.Length < original.Data.Length / 4);
            var written = string.Concat(svg.Descendants(Svg + "text").Where(text => text.Attribute("font-family")!.Value == family).Select(text => text.Value));
            Assert.NotEmpty(written);
            Assert.All(written.EnumerateRunes(), rune => Assert.NotEqual(0, subset.GetGlyphId(rune.Value)));
        }

        // The regular face keeps the advance widths of the font.
        var regular = TrueTypeFile.Parse(faces[0].Data);
        foreach (var c in "Dear")
        {
            Assert.Equal(original.GetAdvanceWidth(original.GetGlyphId(c)), regular.GetAdvanceWidth(regular.GetGlyphId(c)));
        }
    }

    [Fact]
    public void WebFontSubsetter_SameCodePointsInAnotherOrder_GivesTheSameBytes()
    {
        var font = TrueTypeFile.Parse(File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf")));

        var first = WebFontSubsetter.Subset(font, "Hello é€".EnumerateRunes().Select(rune => rune.Value), "f1");
        var second = WebFontSubsetter.Subset(font, "€é olleH".EnumerateRunes().Select(rune => rune.Value), "f1");

        Assert.Equal(first, second);
        var subset = TrueTypeFile.Parse(first);
        Assert.Equal(0, subset.GetGlyphId('Z'));
        Assert.NotEqual(0, subset.GetGlyphId('€'));
    }

    [Fact]
    public void WebFontSubsetter_CompositeGlyphs_KeepTheirRenumberedComponents()
    {
        var font = TrueTypeFile.Parse(File.ReadAllBytes(TemplateRenderingIntegrationTests.ExamplePath("fonts", "Lato-Regular.ttf")));
        var composites = "éèêëàçñöüÉ".Where(c => font.GetComponents(font.GetGlyphId(c)).Count != 0).ToArray();
        Assert.NotEmpty(composites);

        var subset = TrueTypeFile.Parse(WebFontSubsetter.Subset(font, composites.Select(c => (int)c), "f1"));

        foreach (var c in composites)
        {
            var original = font.GetComponents(font.GetGlyphId(c));
            var renumbered = subset.GetComponents(subset.GetGlyphId(c));
            Assert.Equal(original.Count, renumbered.Count);
            for (var i = 0; i < original.Count; i++)
            {
                Assert.Equal(font.GetAdvanceWidth(original[i]), subset.GetAdvanceWidth(renumbered[i]));
                Assert.Equal(font.GetGlyph(original[i]).Length != 0, subset.GetGlyph(renumbered[i]).Length != 0);
            }
        }
    }

    [Fact]
    public async Task Numbers_AreInvariant_WhateverTheCurrentCulture()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.single.json")[0];
        var expected = await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken);

        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(expected, await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.DoesNotMatch(NegativeZero(), expected[0]);
    }

    [Fact]
    public async Task Links_AreAnchorsOverTheirArea()
    {
        var template = DocumentTemplate.Parse("See [the site](https://example.com/a?b=1&c=2).\n");

        var page = Assert.Single(await template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current.CancellationToken));

        var link = Assert.Single(XDocument.Parse(page).Descendants(Svg + "a"));
        Assert.Equal("https://example.com/a?b=1&c=2", link.Attribute("href")!.Value);
        Assert.Single(link.Elements(Svg + "rect"));
    }

    [Fact]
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

        var page = Assert.Single(await template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current.CancellationToken));

        var image = Assert.Single(XDocument.Parse(page).Descendants(Svg + "image"));
        Assert.Equal("none", image.Attribute("preserveAspectRatio")!.Value);
        var href = image.Attribute("href")!.Value;
        Assert.StartsWith("data:image/svg+xml;base64,", href, StringComparison.Ordinal);
        var drawing = Encoding.UTF8.GetString(Convert.FromBase64String(href["data:image/svg+xml;base64,".Length..]));
        XDocument.Parse(drawing);
        Assert.DoesNotContain("alert", drawing, StringComparison.Ordinal);
        Assert.DoesNotContain("evil", drawing, StringComparison.Ordinal);
        Assert.Contains("fill=\"url(#g)\"", drawing, StringComparison.Ordinal);
        Assert.Contains("stroke=\"#000\"", drawing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PngImages_AreDataUris()
    {
        var template = LoadExample("invoices", "invoice.md");
        var record = Records("invoices", "invoices.single.json")[0];

        var page = (await template.RenderSvgPagesAsync(record, cancellationToken: TestContext.Current.CancellationToken))[0];

        var image = Assert.Single(XDocument.Parse(page).Descendants(Svg + "image"));
        Assert.StartsWith("data:image/png;base64,", image.Attribute("href")!.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BadRecord_FailsTheTaskWithATemplateError()
    {
        var template = DocumentTemplate.Parse("Hello {{ missing }}\n");

        var error = await Assert.ThrowsAsync<DocumentTemplateException>(
            () => template.RenderSvgPagesAsync(new { }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(1, error.Line);
    }

    private static void AssertSelfContained(string page)
    {
        foreach (Match match in References().Matches(page))
        {
            Assert.StartsWith("data:", match.Groups[1].Value, StringComparison.Ordinal);
        }

        var anchors = XDocument.Parse(page).Descendants(Svg + "a").Select(a => a.Attribute("href")!.Value);
        Assert.All(anchors, href => Assert.Matches("^(https?:|mailto:)", href));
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
