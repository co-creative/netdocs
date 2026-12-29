using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating;
using UglyToad.PdfPig;

namespace Net.Code.Pdf.UnitTests;

public sealed class RenderMergedTests
{
    private const string FrontMatter =
        "---\nfonts:\n  Lato:\n    regular: Lato.ttf\ntheme:\n  fontName: Lato\n  pageNumberText: \"Page {page} of {pages}\"\n---\n";

    private const string Letter = FrontMatter +
        ":::image path=\"logo.png\" width=2\n:::\n\n# Dear {{ name }}\n\n[our site](https://example.org), [below](#end)\n\n" +
        ":::if condition=long\n:::pageBreak\n:::\n:::\n\nMore for {{ name }}\n\n:::if condition=longer\n:::pageBreak\n:::\n:::\n\n## The end {#end}\n";

    private static readonly Person[] People = [new("Alice"), new("Bob", Long: true), new("Carol", Long: true, Longer: true), new("Dave")];

    [Test]
    public async Task PagesAreThoseOfTheSeparatePdfs()
    {
        var template = Parse(Letter);

        using var merged = PdfDocument.Open(template.RenderMerged(People));

        var separate = People.SelectMany(person => Pages(template.Render(person))).ToArray();
        await Assert.That(separate.Length).IsEqualTo(7);
        await Assert.That(merged.GetPages().Select(Describe)).IsEquivalentTo(separate, CollectionOrdering.Matching);
    }

    [Test]
    public async Task FontsAndImagesAreInThePdfOnce()
    {
        var provider = new CountingProvider();
        var pdf = Text(Parse(Letter, provider).RenderMerged(People));

        await Assert.That(Regex.Count(pdf, "/FontFile2")).IsEqualTo(1);
        await Assert.That(Regex.Count(pdf, @"/Subtype\s*/Image")).IsEqualTo(1);
        await Assert.That(provider.Opened.Count(path => path == "logo.png")).IsEqualTo(1);
    }

    [Test]
    public async Task StandardFontsAreInThePdfOnce()
    {
        var pdf = Text(Parse("Dear {{ name }}").RenderMerged(People));

        await Assert.That(Regex.Count(pdf, @"/BaseFont\s*/Helvetica\b(?!-)")).IsEqualTo(1);
    }

    [Test]
    public async Task ImagesOfTheRecords_AreThoseOfTheirDocument()
    {
        var template = Parse(":::image path=\"{{ name }}.png\" width=2\n:::\n");

        using var merged = PdfDocument.Open(template.RenderMerged([new Person("a"), new Person("b"), new Person("a")]));

        var images = merged.GetPages().Select(page => Convert.ToHexString(page.GetImages().Single().RawBytes)).ToArray();
        await Assert.That(images[0]).IsEqualTo(images[2]);
        await Assert.That(images[0]).IsNotEqualTo(images[1]);
    }

    [Test]
    public async Task DoubleSided_StartsEveryDocumentOnAFront()
    {
        // 1, 2, 3 and 1 pages: empty pages after the first and the third, none after the last.
        var template = Parse(Letter);

        using var merged = PdfDocument.Open(template.RenderMerged(People, mergeSettings: new MergeSettings { DoubleSided = true }));

        var starts = merged.GetPages().Where(page => page.Text.Contains("Dear", StringComparison.Ordinal)).Select(page => page.Number);
        await Assert.That(starts).IsEquivalentTo([1, 3, 5, 9], CollectionOrdering.Matching);
        await Assert.That(merged.GetPages().Where(page => page.Text.Length == 0).Select(page => page.Number)).IsEquivalentTo([2, 8], CollectionOrdering.Matching);
        await Assert.That(merged.NumberOfPages).IsEqualTo(9);
        await Assert.That(merged.GetPage(2).Height).IsEqualTo(merged.GetPage(1).Height);
    }

    [Test]
    public async Task SameInput_SameBytes_AndTheDateIsThatOfTheMerge()
    {
        var template = Parse(Letter);
        var first = template.RenderMerged(People);

        await Assert.That(first.AsSpan().SequenceEqual(template.RenderMerged(People))).IsTrue();
        var dated = Text(template.RenderMerged(People, mergeSettings: new MergeSettings { CreationDate = new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero) }));
        await Assert.That(dated).Contains("D:20261229");
    }

    [Test]
    public async Task CultureIsThatOfTheRecord()
    {
        var template = Parse("Total {{ amount | number:2 }}");
        string[] cultures = ["nl-BE", "en-US"];
        var records = cultures.Select(culture => new { culture, amount = 1.5m });

        using var merged = PdfDocument.Open(template.RenderMerged(records, record => new RenderSettings { Culture = CultureInfo.GetCultureInfo(record.culture) }));

        await Assert.That(merged.GetPage(1).Text).Contains("1,50");
        await Assert.That(merged.GetPage(2).Text).Contains("1.50");
    }

    [Test]
    public async Task TemplateForAnArchive_GivesAPlainPdf()
    {
        var template = Parse(Letter.Replace("---\nfonts:", "---\ndocumentTitle: Letter\nconformance: pdfa-3b\naccessibility: pdfua-1\noutline: true\nfonts:", StringComparison.Ordinal));

        var pdf = Text(template.RenderMerged(People));

        foreach (var key in new[] { "/Metadata", "/OutputIntents", "/StructTreeRoot", "/MarkInfo", "/Outlines", "/Annots", "/AF" })
        {
            await Assert.That(pdf).DoesNotContain(key);
        }
    }

    [Test]
    public async Task SettingsOfOneCustomersFile_AreRefused()
    {
        RenderSettings[] refused =
        [
            new() { Conformance = PdfConformance.PdfA3B },
            new() { Accessibility = PdfAccessibility.PdfUA1 },
            new() { Tagged = true },
            new() { Attachments = [new PdfAttachment("a.txt", "a"u8.ToArray(), "text/plain")] },
            new() { XmpMetadata = new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement("x")) },
            new() { CreationDate = DateTimeOffset.UnixEpoch },
        ];
        foreach (var settings in refused)
        {
            var exception = Assert.ThrowsExactly<DocumentTemplateException>(() =>
                Parse(Letter).RenderMerged(People, person => person.Name == "Bob" ? settings : RenderSettings.Default));

            await Assert.That(exception.Record).IsEqualTo("2");
            await Assert.That(exception.Message).Contains("merged PDF");
        }

        // Turning off what the template asks for is fine.
        var allowed = new RenderSettings { Conformance = PdfConformance.None, Accessibility = PdfAccessibility.None, Tagged = false };
        await Assert.That(Parse(Letter).RenderMerged(People, _ => allowed).Length).IsGreaterThan(0);
    }

    [Test]
    public async Task FailingRecord_IsNamed()
    {
        using var json = JsonDocument.Parse("""[{ "name": "Alice" }, { "name": "Bob" }, { }]""");

        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Parse("Dear {{ name }}").RenderMerged(json.RootElement.EnumerateArray()));

        await Assert.That(exception.Record).IsEqualTo("3");
    }

    [Test]
    public async Task NoRecords_IsAnError()
    {
        var exception = Assert.ThrowsExactly<DocumentTemplateException>(() => Parse("Hello").RenderMerged(Array.Empty<Person>()));

        await Assert.That(exception.Message).Contains("no records");
        Assert.ThrowsExactly<ArgumentNullException>(() => Parse("Hello").RenderMerged<Person>(null!));
    }

    [Test]
    public void Cancelled_Throws()
    {
        using var source = new CancellationTokenSource();
        IEnumerable<Person> Records()
        {
            yield return People[0];
            source.Cancel();
            yield return People[1];
        }

        Assert.Throws<OperationCanceledException>(() => Parse("Dear {{ name }}").RenderMerged(Records(), cancellationToken: source.Token));
    }

    private static DocumentTemplate Parse(string markdown, IAssetProvider? assets = null) =>
        DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "letter.md", Assets = assets ?? new CountingProvider() });

    private static string Text(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    private static string[] Pages(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return [.. document.GetPages().Select(Describe)];
    }

    // Every letter with its place, and the images: what is seen of a page.
    private static string Describe(UglyToad.PdfPig.Content.Page page) => string.Create(
        CultureInfo.InvariantCulture,
        $"{page.Width}x{page.Height} {string.Concat(page.Letters.Select(letter => $"{letter.Value}@{letter.StartBaseLine.X:F2},{letter.StartBaseLine.Y:F2} "))}{string.Concat(page.GetImages().Select(image => image.BoundingBox))}");

    private sealed record Person(string Name, bool Long = false, bool Longer = false);

    private sealed class CountingProvider : IAssetProvider
    {
        public List<string> Opened { get; } = [];

        public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
        {
            Opened.Add(path);
            stream = path == "Lato.ttf"
                ? typeof(RenderMergedTests).Assembly.GetManifestResourceStream("Net.Code.Pdf.UnitTests.Resources.fonts.Lato-Regular.ttf")!
                : new MemoryStream(TestPng.Build(4, 4, 8, 0, (x, y) => (x + y) * (30 + path[0] % 8)), writable: false);
            return true;
        }
    }
}
