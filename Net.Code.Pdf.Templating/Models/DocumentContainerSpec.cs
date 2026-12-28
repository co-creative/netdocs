namespace Net.Code.Pdf.Templating.Models;

internal enum DocumentContainerKind
{
    Quote,
    ListItem,

    /// <summary>A <c>:::column</c>: a part of the text width, next to the other columns of its row.</summary>
    Column
}

/// <summary>
/// A block quote or a list item that flow blocks sit in. Blocks stay a flat list: each one carries the containers
/// around it, outermost first, and the blocks of one container share the same instance (identity tells two equal
/// neighbouring items apart).
/// </summary>
internal sealed class DocumentContainerSpec
{
    public DocumentContainerKind Kind { get; init; }

    /// <summary>A list item's marker (<c>•</c>, <c>–</c>, <c>3.</c>, ...).</summary>
    public string? Marker { get; init; }

    /// <summary>The list a list item belongs to.</summary>
    public DocumentListSpec? List { get; init; }

    /// <summary>The <c>:::columns</c> a column belongs to.</summary>
    public DocumentColumnsSpec? Columns { get; init; }

    /// <summary>A column's width (cm); null for an equal share of what the others leave.</summary>
    public double? WidthCm { get; init; }
}

/// <summary>A <c>:::columns</c> row: all its columns, also those that bound to no block.</summary>
internal sealed class DocumentColumnsSpec(double gapCm, string alignment)
{
    /// <summary>The space between two columns (cm).</summary>
    public double GapCm { get; } = gapCm;

    /// <summary>Where a column shorter than the row goes: <c>top</c>, <c>middle</c> or <c>bottom</c>.</summary>
    public string Alignment { get; } = alignment;

    public List<DocumentContainerSpec> Columns { get; } = [];
}

/// <summary>The values of <c>page.footnotes</c>.</summary>
internal enum DocumentFootnotes
{
    /// <summary>Every note is an endnote.</summary>
    End,

    /// <summary>Every note is at the bottom of the page that refers to it.</summary>
    Page,

    /// <summary>Notes whose label starts with <c>*</c> are at the bottom of the page, the others are endnotes.</summary>
    Marked
}

/// <summary>Where notes print: in the flow (endnotes) or at the bottom of the page that refers to them.</summary>
internal enum DocumentNotePlace
{
    Flow,
    PageBottom
}

/// <summary>A bullet or ordered list: the markers of all its items (for the marker column) and its spacing.</summary>
internal sealed class DocumentListSpec
{
    public bool Tight { get; init; }

    /// <summary>For the list of the notes: where they print; null for any other list.</summary>
    public DocumentNotePlace? Notes { get; init; }

    public IReadOnlyList<string> Markers { get; init; } = [];
}
