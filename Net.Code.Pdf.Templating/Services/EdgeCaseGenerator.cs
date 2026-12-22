using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Checks;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// Generates edge-case records from a template's data shape (openspec edge-case-records): from a base record (a sample,
/// or the minimal record of the shape), one record per variation of one field, named in its <c>$case</c> field
/// (<c>long customer.name</c>, <c>many items</c>, <c>negative items[].amount</c>). Fields are visited in shape order,
/// and per field: its value variations, then <c>missing</c> and <c>null</c> when it is optional, then its fields.
/// Skip rules: a variation that gives the base record again is left out (<c>missing</c> of a field the base doesn't
/// have, <c>single</c> of an array that has one item); <c>empty</c> is left out for a string used under a
/// <c>number</c>, <c>currency</c>, <c>percent</c> or <c>date</c> filter; an <c>any</c> field is varied as a number
/// when it is used under a number filter, as a date under the <c>date</c> filter, not at all under both, else as a
/// string. A variation below an array applies to every item (an empty or missing array gets the minimal item first),
/// and one below a missing object creates the object with its required fields. The output is deterministic.
/// </summary>
internal static class EdgeCaseGenerator
{
    /// <summary>The name of the field that carries each record's case name.</summary>
    public const string CaseField = "$case";

    // Fixed values: chosen for layout, not for realism, and never from the clock.
    private static readonly string[] Words =
    [
        "international", "consulting", "and", "engineering", "services", "for", "the", "maintenance", "of",
        "industrial", "installations", "in", "the", "northern", "region", "with", "extended", "warranty",
    ];

    private const int LongLength = 250;
    private const int UnbrokenLength = 120;

    // Latin with diacritics inside WinAnsi (é, ß, ñ), outside it (Ł, ő), Greek and Cyrillic: one text font can have them.
    private const string NonAscii = "Zoë Ñúñez, Café Straße, Łódź, Gődöllő, Ελληνικά, Кириллица";

    // Apart from the others: few text fonts have CJK glyphs, and a document that needs them needs such a font.
    private const string Cjk = "山田太郎 漢字";

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>A long text with spaces between real words, so line breaking is exercised.</summary>
    public static string LongText { get; } = Repeat(" ", LongLength);

    /// <summary>A long text without spaces, so a word that doesn't fit its line or column shows.</summary>
    public static string UnbrokenText { get; } = Repeat(string.Empty, UnbrokenLength);

    /// <summary>The non-ASCII text of the <c>non-ASCII</c> cases.</summary>
    public static string NonAsciiText => NonAscii;

    /// <summary>The edge-case records as a JSON array: <c>$case</c> first in each record, indented with <c>\n</c>.</summary>
    public static string Generate(DataShape shape, IReadOnlyList<DataUse> uses, JsonElement? sample, EdgeCaseOptions options)
    {
        var cases = Cases(shape, uses, sample, options);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartArray();
            foreach (var (name, record) in cases)
            {
                writer.WriteStartObject();
                writer.WriteString(CaseField, name);
                foreach (var (key, value) in record)
                {
                    if (key == CaseField)
                    {
                        continue;
                    }

                    writer.WritePropertyName(key);
                    WriteNode(writer, value);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        stream.WriteByte((byte)'\n');
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The cases in order: their names and records (without <c>$case</c>).</summary>
    public static IReadOnlyList<(string Name, JsonObject Record)> Cases(
        DataShape shape,
        IReadOnlyList<DataUse> uses,
        JsonElement? sample,
        EdgeCaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(uses);
        ArgumentNullException.ThrowIfNull(options);
        if (options.ManyItems < 2)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.ManyItems,
                "The number of items of the many cases must be at least 2.");
        }

        var filters = Filters(shape, uses);
        JsonObject baseRecord;
        if (sample is { } element)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException($"The sample record must be a JSON object, not {element.ValueKind}.", nameof(sample));
            }

            baseRecord = (JsonObject)JsonNode.Parse(element.GetRawText())!;
            baseRecord.Remove(CaseField);
        }
        else
        {
            baseRecord = new Minimal(filters).Object(shape.Fields);
        }

        var generator = new Generator(baseRecord, filters, options.ManyItems);
        foreach (var field in shape.Fields)
        {
            generator.Visit(field, [], string.Empty);
        }

        return generator.Results;
    }

    /// <summary>
    /// Minimal values: the shortest valid value of every required field (<c>"A"</c>, 1, <see langword="true"/>, a mid-year
    /// date), one item in every array, no optional fields; an <c>any</c> field as its filters need it.
    /// </summary>
    private sealed class Minimal(Dictionary<(DataField, bool), FilterUse> filters)
    {
        public JsonObject Object(IReadOnlyList<DataField> fields)
        {
            var record = new JsonObject();
            foreach (var field in fields)
            {
                if (!field.Optional)
                {
                    record[field.Name] = Field(field);
                }
            }

            return record;
        }

        public JsonNode Item(DataField array) => array.ItemKind == DataFieldKind.Object
            ? Object(array.Children)
            : Value(array.ItemKind ?? DataFieldKind.Any, filters.GetValueOrDefault((array, true)));

        private JsonNode Field(DataField field) => field.Kind switch
        {
            DataFieldKind.Object => Object(field.Children),
            DataFieldKind.Array => new JsonArray(Item(field)),
            _ => Value(field.Kind, filters.GetValueOrDefault((field, false)))
        };

        private static JsonNode Value(DataFieldKind kind, FilterUse filterUse) => EffectiveKind(kind, filterUse) switch
        {
            DataFieldKind.Number or DataFieldKind.Integer => JsonValue.Create(1),
            DataFieldKind.Boolean => JsonValue.Create(true),
            DataFieldKind.Date => JsonValue.Create("2026-06-15"),
            DataFieldKind.DateTime => JsonValue.Create("2026-06-15T12:00:00"),
            _ => JsonValue.Create("A")
        };
    }

    // How an 'any' field is varied: from the filters it is used under. Null: not at all (number and date filters).
    private static DataFieldKind? EffectiveKind(DataFieldKind kind, FilterUse filters)
    {
        if (kind != DataFieldKind.Any)
        {
            return kind;
        }

        return (filters & (FilterUse.Number | FilterUse.Date)) switch
        {
            FilterUse.Number | FilterUse.Date => null,
            FilterUse.Number => DataFieldKind.Number,
            FilterUse.Date => DataFieldKind.Date,
            _ => DataFieldKind.String
        };
    }

    // How each field (or its items) is used: the formatting filters, and whether it is printed as text.
    private static Dictionary<(DataField Field, bool Item), FilterUse> Filters(DataShape shape, IReadOnlyList<DataUse> uses)
    {
        var filters = new Dictionary<(DataField, bool), FilterUse>();
        foreach (var use in uses)
        {
            var kind = use.Filter switch
            {
                PlaceholderFilterKind.Number or PlaceholderFilterKind.Currency or PlaceholderFilterKind.Percent => FilterUse.Number,
                PlaceholderFilterKind.Date => FilterUse.Date,
                _ => FilterUse.None
            };
            kind |= use is { Kind: DataUseKind.Placeholder, ImagePath: false } ? FilterUse.Text : FilterUse.Other;
            if (use.Kind is DataUseKind.RowsFrom or DataUseKind.Each || CheckShape.ResolveField(shape.Fields, use) is not { } resolved)
            {
                continue;
            }

            var key = (resolved.Field, resolved.Item);
            filters[key] = filters.GetValueOrDefault(key) | kind;
        }

        return filters;
    }

    private static string Repeat(string separator, int length)
    {
        var builder = new StringBuilder();
        var index = 0;
        while (builder.Length < length)
        {
            var word = Words[index % Words.Length];
            if (separator.Length == 0)
            {
                word = char.ToUpperInvariant(word[0]) + word[1..];
            }
            else if (builder.Length != 0)
            {
                builder.Append(separator);
            }

            builder.Append(word);
            index++;
        }

        return builder.ToString(0, length).TrimEnd();
    }

    private static void WriteNode(Utf8JsonWriter writer, JsonNode? node)
    {
        if (node is null)
        {
            writer.WriteNullValue();
            return;
        }

        node.WriteTo(writer);
    }

    [Flags]
    private enum FilterUse
    {
        None = 0,
        Number = 1,
        Date = 2,

        /// <summary>Printed as text by a placeholder.</summary>
        Text = 4,

        /// <summary>Used otherwise: a <c>:::if</c> condition or an image path.</summary>
        Other = 8,
    }

    /// <summary>A step of a field's path: a field of an object, or every item of an array.</summary>
    private readonly record struct Step(DataField Field, bool Items);

    private sealed class Generator(JsonObject baseRecord, Dictionary<(DataField, bool), FilterUse> filters, int many)
    {
        private readonly Minimal _minimal = new(filters);

        // Returned by a variation to remove the field.
        private static readonly JsonNode Remove = JsonValue.Create("remove")!;

        public List<(string Name, JsonObject Record)> Results { get; } = [];

        public void Visit(DataField field, IReadOnlyList<Step> parent, string prefix)
        {
            var path = prefix.Length == 0 ? field.Name : $"{prefix}.{field.Name}";
            var steps = parent.Append(new Step(field, Items: false)).ToList();
            switch (field.Kind)
            {
                case DataFieldKind.Array:
                    Add($"empty {path}", steps, _ => new JsonArray());
                    Add($"single {path}", steps, current => new JsonArray(FirstItem(field, current)));
                    Add($"many {path}", steps, current => ManyItems(field, current));
                    break;
                case DataFieldKind.Object:
                    break;
                default:
                    Values(field.Kind, filters.GetValueOrDefault((field, false)), path, steps);
                    break;
            }

            if (field.Optional)
            {
                Add($"missing {path}", steps, _ => Remove);
                Add($"null {path}", steps, _ => null);
            }

            if (field.Kind == DataFieldKind.Object)
            {
                foreach (var child in field.Children)
                {
                    Visit(child, steps, path);
                }
            }
            else if (field.Kind == DataFieldKind.Array)
            {
                var items = steps.Append(new Step(field, Items: true)).ToList();
                if (field.ItemKind == DataFieldKind.Object)
                {
                    foreach (var child in field.Children)
                    {
                        Visit(child, items, path + "[]");
                    }
                }
                else
                {
                    Values(field.ItemKind ?? DataFieldKind.Any, filters.GetValueOrDefault((field, true)), path + "[]", items);
                }
            }
        }

        private void Values(DataFieldKind kind, FilterUse filterUse, string path, List<Step> steps)
        {
            // A field only used as a condition or an image path prints no text: its text has no layout to break.
            if ((filterUse & (FilterUse.Text | FilterUse.Other)) == FilterUse.Other)
            {
                return;
            }

            switch (EffectiveKind(kind, filterUse))
            {
                case DataFieldKind.String:
                    Add($"long {path}", steps, _ => JsonValue.Create(LongText));
                    Add($"unbroken {path}", steps, _ => JsonValue.Create(UnbrokenText));
                    if ((filterUse & (FilterUse.Number | FilterUse.Date)) == FilterUse.None)
                    {
                        Add($"empty {path}", steps, _ => JsonValue.Create(string.Empty));
                    }

                    Add($"non-ASCII {path}", steps, _ => JsonValue.Create(NonAscii));
                    Add($"CJK {path}", steps, _ => JsonValue.Create(Cjk));
                    break;
                case DataFieldKind.Number:
                    Add($"zero {path}", steps, _ => JsonValue.Create(0));
                    Add($"negative {path}", steps, _ => JsonValue.Create(-1234.56m));
                    Add($"large {path}", steps, _ => JsonValue.Create(1234567890.12m));
                    Add($"decimals {path}", steps, _ => JsonValue.Create(3.14159265358979m));
                    break;
                case DataFieldKind.Integer:
                    Add($"zero {path}", steps, _ => JsonValue.Create(0));
                    Add($"large {path}", steps, _ => JsonValue.Create(1234567890));
                    break;
                case DataFieldKind.Date:
                    Add($"year start {path}", steps, _ => JsonValue.Create("2024-01-01"));
                    Add($"year end {path}", steps, _ => JsonValue.Create("2024-12-31"));
                    Add($"leap day {path}", steps, _ => JsonValue.Create("2024-02-29"));
                    break;
                case DataFieldKind.DateTime:
                    Add($"year start {path}", steps, _ => JsonValue.Create("2024-01-01T00:00:00"));
                    Add($"year end {path}", steps, _ => JsonValue.Create("2024-12-31T23:59:59"));
                    Add($"leap day {path}", steps, _ => JsonValue.Create("2024-02-29T12:00:00"));
                    break;
            }
        }

        private JsonNode FirstItem(DataField array, JsonNode? current) =>
            current is JsonArray { Count: > 0 } items && items[0] is { } first ? first.DeepClone() : _minimal.Item(array);

        private JsonArray ManyItems(DataField array, JsonNode? current)
        {
            var source = current is JsonArray { Count: > 0 } items ? items.Select(item => item?.DeepClone()).ToList() : null;
            var result = new JsonArray();
            for (var i = 0; i < many; i++)
            {
                result.Add(source is null ? _minimal.Item(array) : source[i % source.Count]?.DeepClone());
            }

            return result;
        }

        // One case: the base with the value at the path replaced; left out when that gives the base again.
        private void Add(string name, List<Step> steps, Func<JsonNode?, JsonNode?> vary)
        {
            var record = (JsonObject)baseRecord.DeepClone();
            Apply(record, steps, 0, vary);
            if (!JsonNode.DeepEquals(record, baseRecord))
            {
                Results.Add((name, record));
            }
        }

        private void Apply(JsonNode container, List<Step> steps, int index, Func<JsonNode?, JsonNode?> vary)
        {
            var step = steps[index];
            var last = index == steps.Count - 1;
            if (step.Items)
            {
                var array = (JsonArray)container;
                for (var i = 0; i < array.Count; i++)
                {
                    if (last)
                    {
                        array[i] = vary(array[i]?.DeepClone());
                    }
                    else
                    {
                        if (array[i] is not JsonObject)
                        {
                            array[i] = _minimal.Item(step.Field);
                        }

                        Apply(array[i]!, steps, index + 1, vary);
                    }
                }

                return;
            }

            var target = (JsonObject)container;
            var key = KeyOf(target, step.Field.Name);
            if (last)
            {
                var value = vary(target[key]?.DeepClone());
                if (ReferenceEquals(value, Remove))
                {
                    target.Remove(key);
                }
                else
                {
                    target[key] = value;
                }

                return;
            }

            var next = steps[index + 1];
            if (next.Items)
            {
                // Items to vary: an empty or missing array gets the minimal item.
                if (target[key] is not JsonArray { Count: > 0 })
                {
                    target[key] = new JsonArray(_minimal.Item(step.Field));
                }
            }
            else if (target[key] is not JsonObject)
            {
                target[key] = _minimal.Object(step.Field.Children);
            }

            Apply(target[key]!, steps, index + 1, vary);
        }

        // The record's own spelling of a field name: exact first, then ignoring case (as binding finds it).
        private static string KeyOf(JsonObject target, string name)
        {
            if (target.ContainsKey(name))
            {
                return name;
            }

            foreach (var (key, _) in target)
            {
                if (key.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return key;
                }
            }

            return name;
        }
    }
}
