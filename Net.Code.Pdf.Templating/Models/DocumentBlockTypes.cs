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

    /// <summary>A code block: <see cref="DocumentBlockSpec.Text"/> in the code font, its lines and spaces kept.</summary>
    public const string Code = "Code";

    /// <summary>A list item without content: only its marker is shown.</summary>
    public const string EmptyItem = "EmptyItem";

    /// <summary>A table of contents (<c>:::toc</c>): <see cref="DocumentBlockSpec.TocEntries"/> with their page numbers.</summary>
    public const string Toc = "Toc";

    /// <summary>
    /// Where the notes referenced so far print (<c>:::footnotes</c>); replaced by the notes when the record is bound.
    /// </summary>
    public const string Footnotes = "Footnotes";

    /// <summary>A <c>:::page</c> directive: which bands the page it is on leaves out.</summary>
    public const string Page = "Page";
}
