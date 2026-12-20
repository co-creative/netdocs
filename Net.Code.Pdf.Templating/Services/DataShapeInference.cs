using System.Globalization;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// The shape of a record inferred from a template without a <c>data:</c> section: the paths it uses become fields
/// (dots make objects, a numeric segment or a <c>rowsFrom</c> an array), a <c>rowsFrom</c> array's items get the row's
/// paths that aren't prefixed <c>record.</c>, filters set the type (<c>number</c>, <c>currency</c> and <c>percent</c> a
/// number, <c>date</c> a date; two different ones give <c>any</c>; none gives <c>any</c>), and a field is optional when
/// every use is inside a <c>:::if</c> or has the <c>default</c> filter. Never enforced.
/// </summary>
internal static class DataShapeInference
{
    public static DataShape Infer(IReadOnlyList<DataUse> uses)
    {
        var root = new Node(string.Empty, 0);
        var rowsNodes = new Dictionary<DataUse, Node>(ReferenceEqualityComparer.Instance);
        foreach (var use in uses)
        {
            var node = Record(root, use, rowsNodes);
            if (use.Kind is DataUseKind.RowsFrom or DataUseKind.Each)
            {
                rowsNodes[use] = node;
            }
        }

        return new DataShape(root.Children.Select(ToField).ToList(), Declared: false);
    }

    private static Node Record(Node root, DataUse use, Dictionary<DataUse, Node> rowsNodes)
    {
        var path = use.Path;
        var scope = root;
        if (path.StartsWith("record.", StringComparison.OrdinalIgnoreCase))
        {
            path = path["record.".Length..];
        }
        else if (use.Rows is { } rows && rowsNodes.TryGetValue(rows, out var rowsNode))
        {
            // Item first: a row path is taken as a field of the item, which is what a row is for.
            scope = rowsNode.ItemNode(use.Line);
        }

        var required = !use.Conditional && use.Filter != PlaceholderFilterKind.Default;
        var current = scope;
        var trail = new List<Node>();
        foreach (var segment in path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            // A numeric segment indexes the array before it (at the top of a scope it's a plain name).
            var index = int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out _);
            current = index && current != scope ? current.ItemNode(use.Line) : current.Child(segment, use.Line);
            trail.Add(current);
        }

        if (trail.Count == 0)
        {
            return scope;
        }

        var leaf = trail[^1];
        if (use.Kind is DataUseKind.RowsFrom or DataUseKind.Each)
        {
            leaf.MakeArray();
        }

        switch (use.Filter)
        {
            case PlaceholderFilterKind.Number or PlaceholderFilterKind.Currency or PlaceholderFilterKind.Percent:
                leaf.Types.Add(DataFieldKind.Number);
                break;
            case PlaceholderFilterKind.Date:
                leaf.Types.Add(DataFieldKind.Date);
                break;
        }

        if (required)
        {
            foreach (var node in trail)
            {
                node.Required = true;
            }
        }

        return leaf;
    }

    private static DataField ToField(Node node)
    {
        if (node.IsArray)
        {
            var item = node.Item;
            return item is { Children.Count: > 0 }
                ? new DataField(node.Name, DataFieldKind.Array, !node.Required, item.Children.Select(ToField).ToList(), DataFieldKind.Object, node.Line)
                : new DataField(node.Name, DataFieldKind.Array, !node.Required, [], item is null ? DataFieldKind.Any : ValueKind(item), node.Line);
        }

        if (node.Children.Count != 0)
        {
            return new DataField(node.Name, DataFieldKind.Object, !node.Required, node.Children.Select(ToField).ToList(), null, node.Line);
        }

        return new DataField(node.Name, ValueKind(node), !node.Required, [], null, node.Line);
    }

    private static DataFieldKind ValueKind(Node node) => node.Types.Count == 1 ? node.Types.First() : DataFieldKind.Any;

    /// <summary>A path segment being inferred; children keep the order of their first use.</summary>
    private sealed class Node(string name, int line)
    {
        public string Name { get; } = name;

        public int Line { get; } = line;

        public List<Node> Children { get; } = [];

        public HashSet<DataFieldKind> Types { get; } = [];

        public bool Required { get; set; }

        public bool IsArray { get; private set; }

        public Node? Item { get; private set; }

        public Node MakeArray()
        {
            IsArray = true;
            return this;
        }

        public Node ItemNode(int line)
        {
            IsArray = true;
            Item ??= new Node(string.Empty, line);
            return Item;
        }

        public Node Child(string segment, int line)
        {
            foreach (var child in Children)
            {
                if (child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
            }

            var node = new Node(segment, line);
            Children.Add(node);
            return node;
        }
    }
}
