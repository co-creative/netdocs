using System.Globalization;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Checks;

/// <summary>
/// The checks against the record's data shape: field paths that the <c>data:</c> declaration doesn't have (checked
/// when the template is parsed), and the fields of the shape the template never uses (<c>allFieldsShown</c>).
/// </summary>
internal static class CheckShape
{
    /// <summary>
    /// The first check path that <paramref name="shape"/> doesn't have, as a line and message, or
    /// <see langword="null"/>. A path may end at an object or an array (it then means what is under it); below an
    /// <c>any</c> field everything passes; <c>when</c>'s <c>count</c> must name an array.
    /// </summary>
    public static (int Line, string Message)? Check(DataShape shape, IReadOnlyList<TemplateCheck> checks)
    {
        foreach (var check in checks)
        {
            foreach (var path in check.Paths)
            {
                if (Resolve(shape.Fields, path) is { Message: { } message })
                {
                    return (path.Line, message);
                }
            }

            if (check.When is CountCondition count &&
                Resolve(shape.Fields, count.Array) is { Field: { } field } &&
                field.Kind is not (DataFieldKind.Array or DataFieldKind.Any))
            {
                return (count.Array.Line,
                    $"when's count names '{count.Array}', which is declared as {DataField.NameOf(field.Kind)}, not an array.");
            }
        }

        return null;
    }

    private static (DataField? Field, string? Message) Resolve(IReadOnlyList<DataField> fields, CheckPath path)
    {
        DataField? current = null;
        var children = fields;
        var inItem = true; // the record is an object
        var written = new List<string>();
        foreach (var segment in path.Segments)
        {
            if (current?.Kind == DataFieldKind.Any)
            {
                return (current, null);
            }

            if (segment.Name is { } name)
            {
                if (!inItem)
                {
                    return (null,
                        $"'{Text(written)}' is declared as an array; name its items with '[]' ('{Text(written)}[].{name}') or one item with '[n]'.");
                }

                if (DataField.Find(children, name) is not { } field)
                {
                    var suggestion = NameSuggestion.Find(name, children.Select(child => child.Name));
                    var where = written.Count == 0 ? "the template's data section" : $"'{Text(written)}'";
                    return (null,
                        $"Check field '{path}' is not declared: {where} has no '{name}'." +
                        (suggestion is null ? string.Empty : $" Did you mean '{Text([.. written, suggestion])}'?"));
                }

                current = field;
                children = field.Children;
                inItem = field.Kind != DataFieldKind.Array;
                written.Add(field.Name);
                if (field.Kind is not (DataFieldKind.Object or DataFieldKind.Array or DataFieldKind.Any) && field.Children.Count == 0)
                {
                    children = [];
                }

                continue;
            }

            if (current is null || current.Kind != DataFieldKind.Array)
            {
                var what = current is null ? "the record" : $"'{Text(written)}'";
                return (null, $"Check field '{path}' indexes {what}, which isn't declared as an array.");
            }

            written.Add(segment.Index == CheckPathSegment.Every ? "[]" : $"[{segment.Index.ToString(CultureInfo.InvariantCulture)}]");
            inItem = true;
            if (current.ItemKind == DataFieldKind.Any)
            {
                return (current, null);
            }

            if (current.ItemKind != DataFieldKind.Object)
            {
                // An array of values: its item is a value, nothing goes below it.
                children = [];
            }
        }

        return (current, null);
    }

    private static string Text(IEnumerable<string> segments)
    {
        var text = string.Empty;
        foreach (var segment in segments)
        {
            text += segment.StartsWith('[') || text.Length == 0 ? segment : "." + segment;
        }

        return text;
    }

    /// <summary>
    /// The fields of <paramref name="shape"/> that no placeholder, condition or <c>rowsFrom</c> of the template uses,
    /// in shape order: each value field (and array of values, and <c>any</c> field) that isn't used itself (a
    /// condition on an object, or the <c>rowsFrom</c> of an array of objects, doesn't use the fields under it). Uses resolve as binding resolves them: <c>record.</c> addresses the record,
    /// in a data-driven table's row the item first, then the record.
    /// </summary>
    public static IReadOnlyList<(string Path, int Line)> UnusedFields(DataShape shape, IReadOnlyList<DataUse> uses)
    {
        var used = new HashSet<DataField>(ReferenceEqualityComparer.Instance);
        foreach (var use in uses)
        {
            foreach (var field in ResolveUse(shape.Fields, use))
            {
                used.Add(field);
            }
        }

        var unused = new List<(string Path, int Line)>();
        Collect(shape.Fields, string.Empty, used, unused);
        return unused;
    }

    private static void Collect(IReadOnlyList<DataField> fields, string prefix, HashSet<DataField> used, List<(string Path, int Line)> unused)
    {
        foreach (var field in fields)
        {
            var path = prefix.Length == 0 ? field.Name : $"{prefix}.{field.Name}";
            if (field.Children.Count == 0)
            {
                if (!used.Contains(field))
                {
                    unused.Add((field.Kind == DataFieldKind.Array ? path + "[]" : path, field.Line));
                }

                continue;
            }

            Collect(field.Children, field.Kind == DataFieldKind.Array ? path + "[]" : path, used, unused);
        }
    }

    /// <summary>
    /// The field a use names, resolved as binding resolves it, and whether it names the field's items (a path ending in
    /// an index, <c>tags.0</c>); <see langword="null"/> when the path doesn't resolve to a field of the shape (or ends
    /// below an <c>any</c> field).
    /// </summary>
    public static (DataField Field, bool Item)? ResolveField(IReadOnlyList<DataField> root, DataUse use)
    {
        var chain = ResolveUse(root, use);
        var segments = use.Path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (chain.Count == 0 || segments.Length == 0)
        {
            return null;
        }

        var last = chain[^1];
        var item = int.TryParse(segments[^1], NumberStyles.None, CultureInfo.InvariantCulture, out _) &&
            last.Kind == DataFieldKind.Array;
        return item || last.Name.Equals(segments[^1], StringComparison.OrdinalIgnoreCase) ? (last, item) : null;
    }

    // The fields on the use's path, from the record (or the row's item) down; empty when it doesn't resolve.
    private static List<DataField> ResolveUse(IReadOnlyList<DataField> root, DataUse use)
    {
        if (use.Path.StartsWith("record.", StringComparison.OrdinalIgnoreCase))
        {
            return ResolveChain(root, use.Path["record.".Length..]).Chain;
        }

        return ResolveScoped(root, use).Chain;
    }

    // As binding: the whole path on the row's (or :::each's) item, else on the enclosing items, else on the record.
    private static (List<DataField> Chain, bool Complete) ResolveScoped(IReadOnlyList<DataField> root, DataUse use)
    {
        if (use.Rows is not { } rows)
        {
            return ResolveChain(root, use.Path);
        }

        var outer = ResolveScoped(root, use with { Rows = rows.Rows });
        var rowChain = ResolveUse(root, rows);
        if (rowChain.Count != 0 && rowChain[^1] is { Kind: DataFieldKind.Array, ItemKind: DataFieldKind.Object } array)
        {
            var inItem = ResolveChain(array.Children, use.Path);
            if (inItem.Complete || (!outer.Complete && inItem.Chain.Count != 0))
            {
                return inItem;
            }
        }

        return outer;
    }

    // The fields along the path, and whether the whole path resolved (a path below an 'any' field does).
    private static (List<DataField> Chain, bool Complete) ResolveChain(IReadOnlyList<DataField> scope, string path)
    {
        var chain = new List<DataField>();
        var children = scope;
        DataField? current = null;
        foreach (var segment in path.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (current is { Kind: DataFieldKind.Array } &&
                int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                continue; // an item of the array: its fields are the array's children
            }

            if (current is { Kind: DataFieldKind.Any })
            {
                return (chain, true);
            }

            if (DataField.Find(children, segment) is not { } field)
            {
                return (chain, false);
            }

            chain.Add(field);
            current = field;
            children = field.Children;
        }

        return (chain, chain.Count != 0);
    }
}
