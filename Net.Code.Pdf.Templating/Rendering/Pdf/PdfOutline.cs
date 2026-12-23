using Net.Code.Pdf.Templating.Rendering.Layout;

namespace Net.Code.Pdf.Templating.Rendering.Pdf;

/// <summary>
/// The explicit destinations of a laid-out document: <c>[page /XYZ left top null]</c> for each anchor, with the page
/// objects allocated before the pages were written.
/// </summary>
internal sealed class Destinations
{
    private readonly Dictionary<string, LayoutAnchor> _anchors;
    private readonly IReadOnlyList<PdfReference>? _pages;
    private readonly double _pageHeight;

    public Destinations(LaidOutDocument document, IReadOnlyList<PdfReference>? pages)
    {
        ArgumentNullException.ThrowIfNull(document);

        _anchors = new Dictionary<string, LayoutAnchor>(StringComparer.Ordinal);
        foreach (var anchor in document.Anchors)
        {
            _anchors.TryAdd(anchor.Id, anchor);
        }

        _pages = pages;
        _pageHeight = document.PageHeight;
    }

    /// <summary>The destination of an id, or null when nothing with that id was placed.</summary>
    public PdfArray? Of(string id)
    {
        if (_pages is null || !_anchors.TryGetValue(id, out var anchor))
        {
            return null;
        }

        return PdfArray.Of(_pages[anchor.Page - 1], PdfName.Of("XYZ"), anchor.X, _pageHeight - anchor.Top, PdfNull.Instance);
    }
}

/// <summary>
/// The document outline (bookmarks): the headings up to the outline's level, nested by level (a heading more than one
/// level deeper than the one before it nests under that one), every item open and pointing at its heading.
/// </summary>
internal static class PdfOutline
{
    /// <summary>Writes the outline and returns the reference of its root, or null without outline or headings.</summary>
    public static PdfReference? Write(PdfWriter writer, LaidOutDocument document, Destinations destinations)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(destinations);

        var root = new Item(0, string.Empty, null);
        var path = new List<Item> { root };
        foreach (var heading in document.Headings.Where(heading => heading.Level <= document.OutlineLevels))
        {
            if (destinations.Of(heading.Id) is not { } destination)
            {
                continue;
            }

            while (path[^1] != root && path[^1].Level >= heading.Level)
            {
                path.RemoveAt(path.Count - 1);
            }

            var item = new Item(heading.Level, heading.Text, destination);
            path[^1].Children.Add(item);
            path.Add(item);
        }

        if (root.Children.Count == 0)
        {
            return null;
        }

        var rootReference = writer.Allocate();
        Allocate(writer, root);
        WriteChildren(writer, root, rootReference);
        writer.Write(rootReference, new PdfDictionary
        {
            ["Type"] = PdfName.Of("Outlines"),
            ["First"] = root.Children[0].Reference!,
            ["Last"] = root.Children[^1].Reference!,
            ["Count"] = root.Descendants,
        });
        return rootReference;
    }

    // References in document order, so the numbering is fixed.
    private static void Allocate(PdfWriter writer, Item parent)
    {
        foreach (var child in parent.Children)
        {
            child.Reference = writer.Allocate();
            Allocate(writer, child);
        }
    }

    private static void WriteChildren(PdfWriter writer, Item parent, PdfReference parentReference)
    {
        for (var index = 0; index < parent.Children.Count; index++)
        {
            var item = parent.Children[index];
            var dictionary = new PdfDictionary
            {
                ["Title"] = PdfString.FromText(PdfString.TruncateText(item.Title)),
                ["Parent"] = parentReference,
                ["Dest"] = item.Destination!,
            };
            if (index > 0)
            {
                dictionary["Prev"] = parent.Children[index - 1].Reference!;
            }

            if (index < parent.Children.Count - 1)
            {
                dictionary["Next"] = parent.Children[index + 1].Reference!;
            }

            if (item.Children.Count > 0)
            {
                dictionary["First"] = item.Children[0].Reference!;
                dictionary["Last"] = item.Children[^1].Reference!;
                dictionary["Count"] = item.Descendants;
                WriteChildren(writer, item, item.Reference!);
            }

            writer.Write(item.Reference!, dictionary);
        }
    }

    private sealed class Item(int level, string title, PdfArray? destination)
    {
        public int Level { get; } = level;

        public string Title { get; } = title;

        public PdfArray? Destination { get; } = destination;

        public List<Item> Children { get; } = [];

        public PdfReference? Reference { get; set; }

        // Every item below this one: all are open, so all are visible.
        public int Descendants => Children.Sum(child => 1 + child.Descendants);
    }
}
