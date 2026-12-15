namespace Net.Code.Pdf.Templating.Models;

internal static class DocumentBlockTypes
{
    public const string Heading = "Heading";
    public const string Paragraph = "Paragraph";
    public const string Table = "Table";
    public const string Image = "Image";
    public const string Divider = "Divider";
    public const string Spacer = "Spacer";
    public const string PageBreak = "PageBreak";

    /// <summary>A list item without content: only its marker is shown.</summary>
    public const string EmptyItem = "EmptyItem";
}
