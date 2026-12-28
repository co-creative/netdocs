namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentBlockSpec
{
    public string Type { get; init; } = string.Empty;

    public string? Text { get; set; }

    /// <summary>
    /// Inline Markdown: <see cref="Text"/> as styled pieces (a hard line break is a <c>\n</c>), or <see langword="null"/>
    /// for plain text.
    /// </summary>
    public List<DocumentSpanSpec>? Spans { get; set; }

    public int? Level { get; init; }

    /// <summary>
    /// A heading's id, the target of <c>#id</c> links: written in the template or derived from the text; a note's id
    /// (<c>fn-1</c>).
    /// </summary>
    public string? Id { get; set; }

    /// <summary>The entries of a table of contents: the headings after it, up to its <see cref="Level"/>.</summary>
    public List<DocumentTocEntrySpec>? TocEntries { get; set; }

    public string? Alignment { get; init; }

    /// <summary>The text properties a <c>:::paragraph</c> sets itself, over the style of its element; null for none.</summary>
    public DocumentStyleSpec? Look { get; init; }

    public double? SpacingCm { get; init; }

    public string? ImagePath { get; init; }

    /// <summary>Whether <see cref="ImagePath"/> was bound from record data (a placeholder in the template's path).</summary>
    public bool ImagePathFromData { get; init; }

    /// <summary>An image's alternative text (bound); empty or <see langword="null"/> for a decorative image.</summary>
    public string? AltText { get; init; }

    /// <summary>Where a click on an image goes (bound), as the link of a span; <see langword="null"/> for none.</summary>
    public string? Link { get; init; }

    /// <summary>The side a <c>:::pageBreak</c> starts on: <c>right</c> (odd pages), <c>left</c> (even pages) or null for the next page.</summary>
    public string? Side { get; init; }

    /// <summary>For a <c>:::page</c> directive: false leaves the header text out on its page.</summary>
    public bool? ShowHeader { get; init; }

    /// <summary>For a <c>:::page</c> directive: false leaves the footer text and the page number out on its page.</summary>
    public bool? ShowFooter { get; init; }

    /// <summary>For a <c>:::page</c> directive: false leaves the page number out on its page.</summary>
    public bool? ShowPageNumber { get; init; }

    /// <summary>Whether a paragraph is an image's caption (from the image's title), set in the <c>caption</c> style.</summary>
    public bool Caption { get; init; }

    /// <summary>Whether a paragraph is a footnote, set in the <c>footnote</c> style.</summary>
    public bool Footnote { get; init; }

    /// <summary>For a page note beside endnotes, made for one reference: its label, the same for every reference to it.</summary>
    public string? FootnoteLabel { get; init; }

    /// <summary>Whether a paragraph or table stays on one page when it fits on one; null for the style's.</summary>
    public bool? KeepTogether { get; init; }

    /// <summary>Whether a paragraph stays with the start of the next block; null for the default (after a colon).</summary>
    public bool? KeepWithNext { get; init; }

    public double? WidthCm { get; init; }

    public double? HeightCm { get; init; }

    public bool? KeepAspectRatio { get; init; }

    public double? LeftCm { get; init; }

    public double? TopCm { get; init; }

    public bool? Border { get; init; }

    public double? PaddingCm { get; init; }

    /// <summary>
    /// Where a positioned block appears: <c>this</c> (the page it is placed on; null means the same), <c>all</c> (that
    /// page and every later one) or <c>following</c> (every later page only).
    /// </summary>
    public string? Pages { get; init; }

    public List<DocumentTableColumnSpec>? Columns { get; set; }

    public List<List<string>>? Rows { get; init; }

    /// <summary>
    /// Inline Markdown of a pipe table's cells: <see cref="Rows"/> as styled pieces (row, cell, span), or
    /// <see langword="null"/> for plain text.
    /// </summary>
    public List<List<List<DocumentSpanSpec>>>? CellSpans { get; set; }

    public bool? Zebra { get; init; }

    /// <summary>Whether a table shows its header row; <see langword="null"/> means it does.</summary>
    public bool? HeaderRow { get; init; }

    /// <summary>Whether a table's row that doesn't fit in the room left is split; <see langword="null"/> means only one taller than a page.</summary>
    public bool? SplitRows { get; init; }

    /// <summary>Table borders: <c>grid</c> (default), <c>rows</c> or <c>none</c>.</summary>
    public string? Borders { get; init; }

    /// <summary>The block quotes and list items around the block, outermost first; <see langword="null"/> for none.</summary>
    public IReadOnlyList<DocumentContainerSpec>? Containers { get; set; }

    /// <summary>The <c>:::group</c>s around the block, outermost first; empty for none.</summary>
    public IReadOnlyList<DocumentGroupSpec> Groups { get; set; } = [];

    /// <summary>Whether an image that doesn't fit its page goes to the top of the next, the text after it before it.</summary>
    public bool Float { get; init; }

    /// <summary>Whether a floating image comes before the next heading of its section's level (<c>float=section</c>).</summary>
    public bool FloatInSection { get; init; }

    /// <summary>Body lines of extra space before the block, from blank lines in the template (0 for none).</summary>
    public int ExtraLinesBefore { get; set; }

    /// <summary>The template line the block comes from (1-based, as in error messages); 0 when unknown.</summary>
    public int Line { get; set; }

    /// <summary>
    /// The data paths a block without spans was bound from (a code block's text, an image path), in order; empty for
    /// fixed content.
    /// </summary>
    public IReadOnlyList<string> DataPaths { get; init; } = [];

    /// <summary>The ranges of a code block's <see cref="Text"/> bound from placeholders.</summary>
    public IReadOnlyList<SourceSegment> TextSegments { get; init; } = [];

    public DocumentBlockSpec Clone() => (DocumentBlockSpec)MemberwiseClone();
}

/// <summary>
/// A <c>:::group</c> (compared by reference): its blocks stay on one page, or (<paramref name="keepTogether"/> false) the
/// quotes, items, code blocks and paragraphs inside may split whatever their style says.
/// </summary>
internal sealed class DocumentGroupSpec(bool keepTogether, bool? keepWithNext)
{
    public bool KeepTogether { get; } = keepTogether;

    /// <summary>Whether the last block stays with the start of the block after the group; null for that block's own.</summary>
    public bool? KeepWithNext { get; } = keepWithNext;
}

/// <summary>An entry of a table of contents: a heading's level, text and id.</summary>
internal sealed record DocumentTocEntrySpec(int Level, string Text, string Id);
