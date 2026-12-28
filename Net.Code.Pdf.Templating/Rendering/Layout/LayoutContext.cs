using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>What every kind of flow block is placed with: the flow, the pages, their structure, the measurer, the notes, the marks and the colours.</summary>
internal sealed record LayoutContext(
    PageFlow Flow,
    PageCanvas Canvas,
    StructureBuilder Structure,
    BlockMeasurer Measurer,
    PageFootnotes Notes,
    ContainerMarks Marks,
    PageFurniture Furniture,
    ILayoutResources Resources,
    RgbColor TextColor,
    RgbColor Accent)
{
    /// <summary>Starts placing a block, whose items go to the structure element <paramref name="node"/>.</summary>
    public void Begin(LayoutBlock block, StructureNode? node)
    {
        Canvas.Begin(new Origin(KindOf(block), block.Line > 0 ? block.Line : null, block is ImageBlock image ? image.DataPaths : [], null));
        Canvas.Node = node;
        Canvas.OpenLink = null;
    }

    /// <summary>
    /// The markers and quote rules around content placed on the current page, and its title for the bands when it is a heading.
    /// </summary>
    public void PlaceMarks(LayoutBlock block, double top, double bottom, double baseline)
    {
        Furniture.HeadingPlaced(block, Canvas.CurrentPage);
        Marks.Placed(block, top, bottom, baseline);
    }

    private static LayoutBlockKind? KindOf(LayoutBlock block) => block switch
    {
        TextBlock { KeepTogether: true } => LayoutBlockKind.Heading,
        TextBlock { PageNote: true } => LayoutBlockKind.Footnote,
        TextBlock { Caption: true } => LayoutBlockKind.Caption,
        TextBlock { Containers: [.., { Kind: DocumentContainerKind.ListItem }] } => LayoutBlockKind.ListItem,
        TextBlock { Containers: [.., { Kind: DocumentContainerKind.Quote }] } => LayoutBlockKind.Quote,
        TextBlock => LayoutBlockKind.Paragraph,
        CodeBlock => LayoutBlockKind.Code,
        TableBlock => LayoutBlockKind.Table,
        ImageBlock => LayoutBlockKind.Image,
        DividerBlock => LayoutBlockKind.Divider,
        EmptyItemBlock => LayoutBlockKind.ListItem,
        TocBlock => LayoutBlockKind.TableOfContents,
        _ => null
    };
}
