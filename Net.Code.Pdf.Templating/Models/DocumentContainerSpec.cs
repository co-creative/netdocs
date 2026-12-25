namespace Net.Code.Pdf.Templating.Models;

internal enum DocumentContainerKind
{
    Quote,
    ListItem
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
