using System.Globalization;
using System.Text;
using System.Text.Json;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Layout;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The logical structure layout builds for tagged PDF (specs/tagged-pdf/spec.md): an element per block with its role,
/// and page furniture (bands, borders, repeated headers, decorative images) left out.
/// </summary>
public sealed class LayoutStructureTests
{
    private static LaidOutDocument Layout(string body, string frontMatter = "documentTitle: T")
    {
        var spec = new MarkdownTemplateDocumentCompiler($"---\n{frontMatter}\n---\n{body}", "t.md")
            .Bind(JsonDocument.Parse("{}").RootElement, new RecordReference(0, null), CultureInfo.InvariantCulture)
            .Spec;
        return LayoutEngine.Layout(spec, new FixedResources(), TestContext.Current!.Execution.CancellationToken);
    }

    // The element tree without content items: "Document(H2,P)".
    private static string Tree(StructureNode node)
    {
        var children = node.Kids.OfType<StructureNode>().Select(Tree).ToArray();
        return children.Length == 0 ? node.Role.ToString() : $"{node.Role}({string.Join(",", children)})";
    }

    private static string TextOf(StructureNode node) =>
        string.Concat(node.Kids.Select(kid => kid switch
        {
            TextRun run => run.Text,
            StructureNode child => TextOf(child),
            _ => string.Empty
        }));

    [Test]
    public async Task HeadingAndTable_GiveH2AndTableWithHeadAndBody()
    {
        var document = Layout("## Lines\n\n| A | B |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |");

        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(H2,Table(THead(TR(TH,TH)),TBody(TR(TD,TD),TR(TD,TD),TR(TD,TD))))");
        var table = document.Structure.Root.Kids.OfType<StructureNode>().Last();
        var cells = table.Kids.OfType<StructureNode>()
            .SelectMany(group => group.Kids.OfType<StructureNode>())
            .Select(row => string.Join("|", row.Kids.OfType<StructureNode>().Select(cell => TextOf(cell).Trim())));
        await Assert.That(cells).IsEquivalentTo(["A|B", "1|2", "3|4", "5|6"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task HeadingLevels_GiveTheirRoles()
    {
        var document = Layout("# One\n\n### Three\n\n###### Six\n\ntext");

        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(H1,H3,H6,P)");
    }

    [Test]
    public async Task Lists_GiveItemsWithLabelAndBody()
    {
        var document = Layout("- a\n- b\n  - c\n\n1. d");

        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(L(LI(Lbl,LBody(P)),LI(Lbl,LBody(P,L(LI(Lbl,LBody(P)))))),L(LI(Lbl,LBody(P))))");
        var item = (StructureNode)((StructureNode)document.Structure.Root.Kids[0]).Kids[0];
        await Assert.That(TextOf((StructureNode)item.Kids[0]).Trim()).IsEqualTo("•");
        await Assert.That(TextOf((StructureNode)item.Kids[1]).Trim()).IsEqualTo("a");
    }

    [Test]
    public async Task QuoteCodeAndDivider_GiveBlockQuoteAndCode_DividerIsFurniture()
    {
        var document = Layout("> quoted\n\n```\ncode\n```\n\n---\n\nafter");

        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(BlockQuote(P),Code,P)");
        foreach (var item in document.Pages[0].Items.Where(item => item is LineItem or RectangleItem))
        {
            await Assert.That(document.Structure.NodeOf(item)).IsNull();
        }
    }

    [Test]
    public async Task ImageCaption_IsAParagraphAfterTheFigure()
    {
        var document = Layout("![Growth](chart.png \"Figure 1. Growth\")\n\nAfter.");

        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(Figure,P,P)");
        var caption = document.Structure.Root.Kids.OfType<StructureNode>().ElementAt(1);
        await Assert.That(TextOf(caption)).IsEqualTo("Figure 1. Growth");
    }

    [Test]
    public async Task Images_WithAltAreFigures_WithoutAltAreFurniture()
    {
        var document = Layout("![Company logo](logo.png)\n\n![](rule.png)\n\n:::image path=\"seal.png\" alt=\"Seal\" left=1 top=1\n:::");

        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(Figure,Figure)");
        var figures = document.Structure.Root.Kids.OfType<StructureNode>().ToArray();
        await Assert.That(figures.Select(figure => figure.Alt)).IsEquivalentTo(new string?[] { "Company logo", "Seal" }, CollectionOrdering.Matching);
        var decorative = await Assert.That(document.Pages[0].Items.OfType<ImageItem>()).HasSingleItem(image => image.ImagePath == "rule.png");
        Assert.Null(document.Structure.NodeOf(decorative));
    }

    [Test]
    public async Task Link_IsALinkElementWithItsTextAndClickableArea()
    {
        var document = Layout("Pay at [the shop](https://shop.example) today.");

        var paragraph = await Assert.That(document.Structure.Root.Kids.OfType<StructureNode>()).HasSingleItem();
        await Assert.That(Tree(paragraph)).IsEqualTo("P(Link)");
        var link = await Assert.That(paragraph.Kids.OfType<StructureNode>()).HasSingleItem();
        await Assert.That(TextOf(link)).IsEqualTo("the shop");
        await Assert.That(link.Kids.OfType<LinkItem>()).HasSingleItem();
        await Assert.That(TextOf(paragraph)).IsEqualTo("Pay at the shop today.");
    }

    [Test]
    public async Task TableSplitOverPages_IsOneTable_RepeatedHeaderIsFurniture()
    {
        var rows = new StringBuilder("| Item | Price |\n|---|---|\n");
        for (var i = 0; i < 120; i++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"| item {i} | {i} |\n");
        }

        var document = Layout(rows.ToString());

        await Assert.That(document.Pages.Count > 1).IsTrue();
        var table = await Assert.That(document.Structure.Root.Kids.OfType<StructureNode>()).HasSingleItem();
        await Assert.That(table.Role).IsEqualTo(StructureRole.Table);
        await Assert.That(table.Kids.OfType<StructureNode>().Single(group => group.Role == StructureRole.TBody).Kids.Count).IsEqualTo(120);
        var repeated = document.Pages[1].Items.OfType<TextRun>().Where(run => run.Text.Trim() is "Item" or "Price").ToArray();
        await Assert.That(repeated.Length).IsEqualTo(2);
        foreach (var run in repeated)
        {
            await Assert.That(document.Structure.NodeOf(run)).IsNull();
        }
        foreach (var run in document.Pages[0].Items.OfType<TextRun>().Where(run => run.Text.Trim() is "Item" or "Price"))
        {
            await Assert.That(document.Structure.NodeOf(run)!.Role).IsEqualTo(StructureRole.TH);
        }
    }

    [Test]
    public async Task FooterAndPageNumbers_AreFurniture()
    {
        var document = Layout("# Title\n\ntext", "documentTitle: T\ntheme:\n  footerText: Footer\n  headerText: Header");

        var bands = document.Pages[0].Items.OfType<TextRun>().Where(run => run.Text is "Footer" or "Header" or "1 / 1").ToArray();
        await Assert.That(bands.Length).IsEqualTo(3);
        foreach (var run in bands)
        {
            await Assert.That(document.Structure.NodeOf(run)).IsNull();
        }
        await Assert.That(Tree(document.Structure.Root)).IsEqualTo("Document(H1,P)");
    }

    private sealed class FixedResources : ILayoutResources
    {
        public IFontMetrics GetFont(FontStyle style) => new FixedWidthFont();

        public ImageInfo GetImage(string imagePath) => new(ImageFormat.Png, 20, 10, 3);
    }

    private sealed class FixedWidthFont : IFontMetrics
    {
        public string DisplayName => "Fixed";

        public double Ascent => 0.8;

        public double Descent => -0.2;

        public double LineGap => 0;

        public bool CanRender(int codePoint) => true;

        public double GetAdvanceWidth(int codePoint) => 0.5;
    }
}
