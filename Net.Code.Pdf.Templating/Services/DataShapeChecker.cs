using System.Globalization;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Checks a template against its <c>data:</c> declaration: every path it uses names a declared field (in a
/// data-driven table's row, the item's fields first, then the record's; <c>record.</c> addresses the record), a
/// <c>rowsFrom</c> names an array, a placeholder doesn't name an object or an array (it can never print one, with any
/// filter), and every filter suits its field's type. Paths below an <c>any</c> field pass.
/// </summary>
internal static class DataShapeChecker
{
    /// <summary>The first problem, as a message and the line it is at, or <see langword="null"/> when there is none.</summary>
    public static (int Line, string Message)? Check(DataShape shape, IReadOnlyList<DataUse> uses)
    {
        var root = ShapeNode.Of(shape.Fields);
        foreach (var use in uses)
        {
            if (CheckUse(root, use) is { } message)
            {
                return (use.Line, message);
            }
        }

        return null;
    }

    private static string? CheckUse(ShapeNode root, DataUse use)
    {
        var resolution = ResolveInScope(root, use);
        if (resolution.Node is not { } node)
        {
            var what = use.Kind switch
            {
                DataUseKind.Condition => "Condition path",
                DataUseKind.RowsFrom => "Table rows source",
                DataUseKind.Each => "Repeated blocks source",
                _ => "Field"
            };
            return $"{what} '{use.Path}' is not declared in the template's data section." +
                (resolution.Suggestion.Length != 0 ? resolution.Suggestion : resolution.Declared);
        }

        if (use.Kind is DataUseKind.RowsFrom or DataUseKind.Each && node.Kind is not (DataFieldKind.Array or DataFieldKind.Any))
        {
            var what = use.Kind == DataUseKind.Each ? "Repeated blocks source" : "Table rows source";
            return $"{what} '{use.Path}' must be an array, but it is declared as {DataField.NameOf(node.Kind)}.";
        }

        if (use.Kind == DataUseKind.Placeholder && node.Kind is DataFieldKind.Object or DataFieldKind.Array)
        {
            return Unprintable(use.Path, node);
        }

        return use.Filter switch
        {
            PlaceholderFilterKind.Number or PlaceholderFilterKind.Currency or PlaceholderFilterKind.Percent
                when node.Kind is not (DataFieldKind.Number or DataFieldKind.Integer or DataFieldKind.Any) =>
                $"Filter '{use.FilterName}' needs a number, but '{use.Path}' is declared as {DataField.NameOf(node.Kind)}.",
            PlaceholderFilterKind.Date
                when node.Kind is not (DataFieldKind.Date or DataFieldKind.DateTime or DataFieldKind.Any) =>
                $"Filter 'date' needs a date or datetime, but '{use.Path}' is declared as {DataField.NameOf(node.Kind)}.",
            _ => null
        };
    }

    // A placeholder prints a value; an object or an array never prints, so name what can.
    private static string Unprintable(string path, ShapeNode node)
    {
        if (node.Kind == DataFieldKind.Object)
        {
            var fields = node.Children.Select(child => $"'{path}.{child.Name}'").ToList();
            return fields.Count == 0
                ? $"Field '{path}' is declared as an object and can't be printed; print one of its fields."
                : $"Field '{path}' is declared as an object and can't be printed; print one of its fields: {string.Join(", ", fields)}.";
        }

        var item = node.ItemKind == DataFieldKind.Object && node.Children.Count != 0
            ? $"'{path}.0.{node.Children[0].Name}'"
            : $"'{path}.0'";
        return $"Field '{path}' is declared as an array and can't be printed; repeat its items with " +
            $"':::table rowsFrom={path}', or print one item, such as {item}.";
    }

    // As binding resolves: record. addresses the record; in a row (or a :::each) the whole path on the item, then on the
    // enclosing items, then on the record.
    private static Resolution ResolveInScope(ShapeNode root, DataUse use)
    {
        if (use.Path.StartsWith("record.", StringComparison.OrdinalIgnoreCase))
        {
            return Resolve(root, use.Path["record.".Length..], use.Path[.."record.".Length]);
        }

        if (use.Rows is { } rows)
        {
            var rowsNode = ResolveInScope(root, rows).Node;
            var item = rowsNode?.Kind switch
            {
                DataFieldKind.Array => rowsNode.Item(),
                DataFieldKind.Any => ShapeNode.AnyNode,
                _ => null
            };
            if (item is not null)
            {
                var inItem = Resolve(item, use.Path, string.Empty);
                if (inItem.Node is not null)
                {
                    return inItem;
                }

                var outer = ResolveInScope(root, use with { Rows = rows.Rows });
                return outer.Node is not null || (inItem.Suggestion.Length == 0 && outer.Suggestion.Length != 0) ? outer : inItem;
            }
        }

        return Resolve(root, use.Path, string.Empty);
    }

    private static Resolution Resolve(ShapeNode scope, string path, string prefix)
    {
        var segments = path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return new Resolution(null, string.Empty);
        }

        var current = scope;
        for (var index = 0; index < segments.Length; index++)
        {
            var segment = segments[index];
            switch (current.Kind)
            {
                case DataFieldKind.Any:
                    return new Resolution(ShapeNode.AnyNode, string.Empty);
                case DataFieldKind.Object:
                    if (DataField.Find(current.Children, segment) is not { } field)
                    {
                        var suggestion = NameSuggestion.Find(segment, current.Children.Select(child => child.Name));
                        var suggested = suggestion is null
                            ? string.Empty
                            : $" Did you mean '{prefix}{string.Join('.', segments[..index].Append(suggestion))}'?";
                        var parent = prefix + string.Concat(segments[..index].Select(name => name + "."));
                        return new Resolution(null, suggested) { Declared = DeclaredFields(current, parent) };
                    }

                    current = ShapeNode.Of(field);
                    break;
                case DataFieldKind.Array when int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out _):
                    current = current.Item();
                    break;
                default:
                    return new Resolution(null, string.Empty);
            }
        }

        return new Resolution(current, string.Empty);
    }

    // What to do about an undeclared name nothing resembles: the fields there are, a few of them when there are many.
    private static string DeclaredFields(ShapeNode node, string prefix)
    {
        const int Shown = 10;
        if (node.Children.Count == 0)
        {
            return " Declare it there.";
        }

        var names = node.Children.Take(Shown).Select(child => $"'{prefix}{child.Name}'");
        var more = node.Children.Count > Shown ? $" and {node.Children.Count - Shown} more" : string.Empty;
        return $" Declare it there, or use a declared field: {string.Join(", ", names)}{more}.";
    }

    private readonly record struct Resolution(ShapeNode? Node, string Suggestion)
    {
        public string Declared { get; init; } = string.Empty;
    }

    /// <summary>A value in the shape: a field, the record (an object) or an array's item.</summary>
    private sealed record ShapeNode(DataFieldKind Kind, IReadOnlyList<DataField> Children, DataFieldKind? ItemKind)
    {
        public static ShapeNode AnyNode { get; } = new(DataFieldKind.Any, [], null);

        public static ShapeNode Of(IReadOnlyList<DataField> fields) => new(DataFieldKind.Object, fields, null);

        public static ShapeNode Of(DataField field) => new(field.Kind, field.Children, field.ItemKind);

        public ShapeNode Item() => new(ItemKind ?? DataFieldKind.Any, ItemKind == DataFieldKind.Object ? Children : [], null);
    }
}
