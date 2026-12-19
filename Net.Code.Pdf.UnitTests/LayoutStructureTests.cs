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
        return LayoutEngine.Layout(spec, new FixedResources(), TestContext.Current.CancellationToken);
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

    [Fact]
    public void HeadingAndTable_GiveH2AndTableWithHeadAndBody()
    {
        var document = Layout("## Lines\n\n| A | B |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |");

        Assert.Equal(
            "Document(H2,Table(THead(TR(TH,TH)),TBody(TR(TD,TD),TR(TD,TD),TR(TD,TD))))",
            Tree(document.Structure.Root));
        var table = document.Structure.Root.Kids.OfType<StructureNode>().Last();
        var cells = table.Kids.OfType<StructureNode>()
            .SelectMany(group => group.Kids.OfType<StructureNode>())
            .Select(row => string.Join("|", row.Kids.OfType<StructureNode>().Select(cell => TextOf(cell).Trim())));
        Assert.Equal(["A|B", "1|2", "3|4", "5|6"], cells);
    }

    [Fact]
    public void HeadingLevels_GiveTheirRoles()
    {
        var document = Layout("# One\n\n### Three\n\n###### Six\n\ntext");

        Assert.Equal("Document(H1,H3,H6,P)", Tree(document.Structure.Root));
    }

    [Fact]
    public void Lists_GiveItemsWithLabelAndBody()
    {
        var document = Layout("- a\n- b\n  - c\n\n1. d");

        Assert.Equal(
            "Document(L(LI(Lbl,LBody(P)),LI(Lbl,LBody(P,L(LI(Lbl,LBody(P)))))),L(LI(Lbl,LBody(P))))",
            Tree(document.Structure.Root));
        var item = (StructureNode)((StructureNode)document.Structure.Root.Kids[0]).Kids[0];
        Assert.Equal("•", TextOf((StructureNode)item.Kids[0]).Trim());
        Assert.Equal("a", TextOf((StructureNode)item.Kids[1]).Trim());
    }

    [Fact]
    public void QuoteCodeAndDivider_GiveBlockQuoteAndCode_DividerIsFurniture()
    {
        var document = Layout("> quoted\n\n```\ncode\n```\n\n---\n\nafter");

        Assert.Equal("Document(BlockQuote(P),Code,P)", Tree(document.Structure.Root));
        Assert.All(document.Pages[0].Items.Where(item => item is LineItem or RectangleItem), item => Assert.Null(document.Structure.NodeOf(item)));
    }

    [Fact]
    public void Images_WithAltAreFigures_WithoutAltAreFurniture()
    {
        var document = Layout("![Company logo](logo.png)\n\n![](rule.png)\n\n:::image path=\"seal.png\" alt=\"Seal\" left=1 top=1\n:::");

        Assert.Equal("Document(Figure,Figure)", Tree(document.Structure.Root));
        var figures = document.Structure.Root.Kids.OfType<StructureNode>().ToArray();
        Assert.Equal(["Company logo", "Seal"], figures.Select(figure => figure.Alt));
        var decorative = Assert.Single(document.Pages[0].Items.OfType<ImageItem>(), image => image.ImagePath == "rule.png");
        Assert.Null(document.Structure.NodeOf(decorative));
    }

    [Fact]
    public void Link_IsALinkElementWithItsTextAndClickableArea()
    {
        var document = Layout("Pay at [the shop](https://shop.example) today.");

        var paragraph = Assert.Single(document.Structure.Root.Kids.OfType<StructureNode>());
        Assert.Equal("P(Link)", Tree(paragraph));
        var link = Assert.Single(paragraph.Kids.OfType<StructureNode>());
        Assert.Equal("the shop", TextOf(link));
        Assert.Single(link.Kids.OfType<LinkItem>());
        Assert.Equal("Pay at the shop today.", TextOf(paragraph));
    }

    [Fact]
    public void TableSplitOverPages_IsOneTable_RepeatedHeaderIsFurniture()
    {
        var rows = new StringBuilder("| Item | Price |\n|---|---|\n");
        for (var i = 0; i < 120; i++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"| item {i} | {i} |\n");
        }

        var document = Layout(rows.ToString());

        Assert.True(document.Pages.Count > 1);
        var table = Assert.Single(document.Structure.Root.Kids.OfType<StructureNode>());
        Assert.Equal(StructureRole.Table, table.Role);
        Assert.Equal(120, table.Kids.OfType<StructureNode>().Single(group => group.Role == StructureRole.TBody).Kids.Count);
        var repeated = document.Pages[1].Items.OfType<TextRun>().Where(run => run.Text.Trim() is "Item" or "Price").ToArray();
        Assert.Equal(2, repeated.Length);
        Assert.All(repeated, run => Assert.Null(document.Structure.NodeOf(run)));
        Assert.All(document.Pages[0].Items.OfType<TextRun>().Where(run => run.Text.Trim() is "Item" or "Price"),
            run => Assert.Equal(StructureRole.TH, document.Structure.NodeOf(run)!.Role));
    }

    [Fact]
    public void FooterAndPageNumbers_AreFurniture()
    {
        var document = Layout("# Title\n\ntext", "documentTitle: T\ntheme:\n  footerText: Footer\n  headerText: Header");

        var bands = document.Pages[0].Items.OfType<TextRun>().Where(run => run.Text is "Footer" or "Header" or "1 / 1").ToArray();
        Assert.Equal(3, bands.Length);
        Assert.All(bands, run => Assert.Null(document.Structure.NodeOf(run)));
        Assert.Equal("Document(H1,P)", Tree(document.Structure.Root));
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
