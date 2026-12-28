using System.Globalization;
using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;
using UglyToad.PdfPig.Tokens;

namespace Net.Code.Pdf.UnitTests;

/// <summary>Images that are links: <c>link</c> on <c>:::image</c> and <c>[![alt](path)](destination)</c> (openspec image-links).</summary>
public sealed class ImageLinkTests
{
    private const string Url = "https://shop.example/book";

    private static LaidOutDocument Layout(string body, string page = "", string data = "{}")
    {
        var spec = new MarkdownTemplateDocumentCompiler($"---\ndocumentTitle: T\n{page}---\n{body}", "t.md")
            .Bind(JsonDocument.Parse(data).RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;
        return LayoutEngine.Layout(spec, new Resources(), TestContext.Current!.Execution.CancellationToken);
    }

    // The links of the images: on the same page as the image, and exactly over it.
    private static async Task<IReadOnlyList<(int Page, LinkItem Link)>> LinksOverImages(LaidOutDocument document)
    {
        var links = new List<(int, LinkItem)>();
        for (var page = 0; page < document.Pages.Count; page++)
        {
            foreach (var image in document.Pages[page].Items.OfType<ImageItem>())
            {
                var link = await Assert.That(document.Pages[page].Items.OfType<LinkItem>()).HasSingleItem(link =>
                    (link.X, link.Top, link.Width, link.Height) == (image.X, image.Top, image.Width, image.Height));
                links.Add((page + 1, link));
            }
        }

        return links;
    }

    private static string Tree(StructureNode node)
    {
        var children = node.Kids.OfType<StructureNode>().Select(Tree).ToArray();
        return children.Length == 0 ? node.Role.ToString() : $"{node.Role}({string.Join(",", children)})";
    }

    private static string Fails(string body) =>
        Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"# T\n\n{body}")).Message;

    private static readonly string Svg = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='90pt' height='60pt'%3E%3Crect width='90' height='60'/%3E%3C/svg%3E";

    [Test]
    [Arguments("[![Shop](qr.png)](https://shop.example/book)")]
    [Arguments("[![Shop][image]][shop]\n\n[image]: qr.png\n[shop]: https://shop.example/book")]
    [Arguments(":::image path=\"qr.png\" alt=\"Shop\" link=\"https://shop.example/book\"\n:::")]
    [Arguments(":::image path=\"qr.png\" alt=\"Shop\" link=\"https://shop.example/book\" width=3 alignment=right\n:::")]
    [Arguments(":::image path=\"qr.png\" alt=\"Shop\" link=\"https://shop.example/book\" left=2 top=3\n:::")]
    [Arguments(":::group keepTogether=true\n:::image path=\"qr.png\" alt=\"Shop\" link=\"https://shop.example/book\"\n:::\n:::")]
    [Arguments(":::columns\n:::column\nText\n:::\n:::column\n:::image path=\"qr.png\" alt=\"Shop\" link=\"https://shop.example/book\"\n:::\n:::\n:::")]
    public async Task Link_CoversTheImage_InALinkElement(string body)
    {
        var document = Layout(body);

        var (_, link) = await Assert.That(await LinksOverImages(document)).HasSingleItem();
        await Assert.That(link.Uri).IsEqualTo(Url);
        await Assert.That(Tree(document.Structure.Root)).Contains("Link(Figure)", StringComparison.Ordinal);
        await Assert.That(document.Structure.NodeOf(link)!.Role).IsEqualTo(StructureRole.Link);
    }

    [Test]
    public async Task Caption_KeepsItsOwnLinks()
    {
        foreach (var body in new[]
        {
            $":::image path=\"qr.png\" alt=\"Shop\" link=\"{Url}\"\nSee [more](https://more.example).\n:::",
            $"[![Shop](qr.png \"See [more](https://more.example).\")]({Url})"
        })
        {
            var document = Layout(body);

            await Assert.That((await LinksOverImages(document)).Single().Link.Uri).IsEqualTo(Url);
            var links = document.Pages[0].Items.OfType<LinkItem>().ToArray();
            await Assert.That(links.Select(link => link.Uri)).IsEquivalentTo([Url, "https://more.example"], CollectionOrdering.Matching);
            await Assert.That(links[1].Top).IsGreaterThanOrEqualTo(links[0].Top + links[0].Height);
            await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(Link(Figure),P(Link))");
        }
    }

    [Test]
    [Arguments("true")]
    [Arguments("section")]
    public async Task FloatingImage_TakesItsLinkToTheNextPage(string floating)
    {
        var document = Layout(
            $"# Title\n\nOne\n\n:::spacer height=3\n:::\n\n:::image path=\"qr.png\" height=4 alt=\"Shop\" link=\"{Url}\" float={floating}\nCaption\n:::\n\nAfter",
            "page:\n  width: 10\n  height: 10\n  margins: 1.5\n");

        await Assert.That((await LinksOverImages(document)).Single().Page).IsEqualTo(2);

        // Read where the template has it.
        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(H1,P,Link(Figure),P,P)");
    }

    [Test]
    public async Task FacingPagesAndRepeatedImages_KeepTheLinkOverTheImage()
    {
        var document = Layout(
            $":::image path=\"logo.png\" left=1 top=1 pages=all alt=\"Logo\" link=\"{Url}\"\n:::\n\nOne\n\n:::pageBreak\n:::\n\n[![Shop](qr.png)]({Url})",
            "page:\n  margins: 2\n  marginInner: 3\n  marginOuter: 1\n  facingPages: true\n");

        await Assert.That((await LinksOverImages(document)).Select(link => link.Page)).IsEquivalentTo([1, 2, 2], CollectionOrdering.Any);
    }

    [Test]
    public async Task Placeholders_AreBoundInTheLink()
    {
        const string data = """{ "url": "https://shop.example/book", "id": 7 }""";
        foreach (var (link, expected) in new[] { ("{{ url }}", Url), ("https://shop.example/{{ id }}?x={{ id }}", "https://shop.example/7?x=7"), ("mailto:a@shop.example", "mailto:a@shop.example") })
        {
            foreach (var body in new[] { $":::image path=\"qr.png\" alt=\"Shop\" link=\"{link}\"\n:::", $"[![Shop](qr.png)]({(link.Contains("{{ url", StringComparison.Ordinal) ? link : $"<{link}>")})" })
            {
                await Assert.That((await LinksOverImages(Layout(body, data: data))).Single().Link.Uri).IsEqualTo(expected);
            }
        }
    }

    [Test]
    public async Task DeclaredData_KnowsTheFieldsOfTheLink()
    {
        foreach (var body in new[] { ":::image path=\"qr.png\" alt=\"Shop\" link=\"{{ ulr }}\"\n:::", "[![Shop](qr.png)]({{ ulr }})" })
        {
            var error = Assert.ThrowsExactly<DocumentTemplateException>(() => DocumentTemplate.Parse($"---\ndata:\n  url: string\n---\n{body}"));
            await Assert.That(error.Message).Contains("ulr", StringComparison.Ordinal);
        }
    }

    [Test]
    public async Task UnsupportedDestinations_FailAsThoseOfATextLink()
    {
        foreach (var link in new[] { "javascript:alert(1)", "other.md", "ftp://shop.example" })
        {
            await Assert.That(Fails($":::image path=\"qr.png\" link=\"{link}\"\n:::")).Contains($"Link to '{link}': only http, https and mailto links", StringComparison.Ordinal);
            await Assert.That(Fails($"[![Shop](qr.png)]({link})")).Contains($"Link to '{link}': only http, https and mailto links", StringComparison.Ordinal);
        }

        await Assert.That(Fails(":::image path=\"qr.png\" link=\"\"\n:::")).Contains("Link to ''", StringComparison.Ordinal);
        await Assert.That(Fails(":::image path=\"qr.png\" link=\"https://a.example/{{ x | nofilter }}\"\n:::")).Contains("nofilter", StringComparison.Ordinal);
        await Assert.That(Fails("[![Shop](qr.png) text](https://shop.example)")).Contains("Images must be alone in their paragraph", StringComparison.Ordinal);

        var template = DocumentTemplate.Parse($":::image path=\"{Svg}\" link=\"{{{{ url }}}}\"\n:::");
        var unsafeLink = Assert.ThrowsExactly<DocumentTemplateException>(() => template.Render(new { url = "javascript:alert(1)" }));
        await Assert.That(unsafeLink.Message).Contains("has the scheme 'javascript'", StringComparison.Ordinal);
    }

    [Test]
    public async Task InternalLink_GoesToTheHeading_AndAnUnknownOneFails()
    {
        await Assert.That((await LinksOverImages(Layout("[![Shop](qr.png)](#prices)\n\n# Prices"))).Single().Link.Uri).IsEqualTo("#prices");

        var error = Assert.ThrowsExactly<DocumentTemplateException>(() =>
            DocumentTemplate.Parse($":::image path=\"{Svg}\" link=\"#price\"\n:::\n\n# Prices").Render(new { }));
        await Assert.That(error.Message).Contains("no heading has the id 'price'. Did you mean '#prices'?", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("Shop & more", "Shop & more")]
    [Arguments("", Url)]
    public async Task TaggedPdf_DescribesTheLinkWithTheAlternativeText_OrTheDestination(string alt, string description)
    {
        var bytes = DocumentTemplate.Parse($"---\ndocumentTitle: T\ntagged: true\n---\n:::image path=\"{Svg}\" alt=\"{alt}\" link=\"{Url}\"\n:::").Render(new { });

        using var pdf = new PdfArchiveReader(bytes);
        var page = pdf.Document.GetPage(1);
        var annotations = (ArrayToken)pdf.Resolve(page.Dictionary.Data["Annots"]);
        var annotation = (DictionaryToken)pdf.Resolve(await Assert.That(annotations.Data).HasSingleItem());
        await Assert.That(((StringToken)annotation.Data["Contents"]).Data).IsEqualTo(description);
        await Assert.That(annotation.Data.ContainsKey("StructParent")).IsTrue();
        await Assert.That(page.GetHyperlinks().Single().Uri).IsEqualTo(Url);
        await Assert.That(page.GetMarkedContents().Select(content => content.Tag)).Contains("Figure");
    }

    [Test]
    public async Task PdfUA_WarnsAboutALinkedImageWithoutAlternativeText()
    {
        foreach (var body in new[] { $":::image path=\"{Svg}\" link=\"{Url}\"\n:::", "[![](invoices/assets/logo.png)](https://shop.example)" })
        {
            var examples = TemplateRenderingIntegrationTests.ExamplePath();
            var template = DocumentTemplate.Parse(
                $"---\ndocumentTitle: T\naccessibility: pdfua-1\nfonts:\n  Lato:\n    regular: fonts/Lato-Regular.ttf\n    bold: fonts/Lato-Bold.ttf\ntheme:\n  fontName: Lato\n---\n# T\n\n{body}",
                new TemplateOptions { Name = "t.md", Assets = new DirectoryAssetProvider(examples, examples) });
            await Assert.That((await Assert.That(template.Warnings).HasSingleItem()).Message).Contains("is a link without alternative text", StringComparison.Ordinal);
        }
    }

    private sealed class Resources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new FixedFont();

        public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 90, 60, 3);
    }

    private sealed class FixedFont : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
