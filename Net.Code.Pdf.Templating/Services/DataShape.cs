namespace Net.Code.Pdf.Templating.Services;

/// <summary>The type of a field in a record's data shape.</summary>
internal enum DataFieldKind
{
    String,
    Number,
    Integer,
    Boolean,
    Date,
    DateTime,
    Any,
    Object,
    Array,
}

/// <summary>
/// A field of a record's data shape: a value of <see cref="Kind"/>, an object with <see cref="Children"/>, or an array
/// whose items are of <see cref="ItemKind"/> (objects with <see cref="Children"/> when that is
/// <see cref="DataFieldKind.Object"/>). An optional field may be missing or <c>null</c>. <see cref="Line"/> is the
/// template line that declares it (or first uses it, for an inferred shape).
/// </summary>
internal sealed record DataField(
    string Name,
    DataFieldKind Kind,
    bool Optional,
    IReadOnlyList<DataField> Children,
    DataFieldKind? ItemKind,
    int Line)
{
    /// <summary>The supported type names of the <c>data:</c> section, as the docs write them.</summary>
    public static readonly string[] TypeNames = ["string", "number", "integer", "boolean", "date", "datetime", "any"];

    /// <summary>The type name of a value kind (<c>string</c>, <c>datetime</c>, ...), as messages write it.</summary>
    public static string NameOf(DataFieldKind kind) => kind switch
    {
        DataFieldKind.Object => "an object",
        DataFieldKind.Array => "an array",
        _ => kind.ToString().ToLowerInvariant()
    };

    /// <summary>The value kind of a type name of the <c>data:</c> section, ignoring case.</summary>
    public static bool TryParseKind(string name, out DataFieldKind kind)
    {
        kind = name.ToLowerInvariant() switch
        {
            "string" => DataFieldKind.String,
            "number" => DataFieldKind.Number,
            "integer" => DataFieldKind.Integer,
            "boolean" => DataFieldKind.Boolean,
            "date" => DataFieldKind.Date,
            "datetime" => DataFieldKind.DateTime,
            "any" => DataFieldKind.Any,
            _ => (DataFieldKind)(-1)
        };
        return Enum.IsDefined(kind);
    }

    /// <summary>The field among <paramref name="fields"/> named <paramref name="name"/> (ignoring case, as binding does).</summary>
    public static DataField? Find(IReadOnlyList<DataField> fields, string name)
    {
        foreach (var field in fields)
        {
            if (field.Name.Equals(name, StringComparison.Ordinal))
            {
                return field;
            }
        }

        foreach (var field in fields)
        {
            if (field.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return field;
            }
        }

        return null;
    }
}

/// <summary>
/// The shape of one record: its fields in template order. <see cref="Declared"/> when it comes from the template's
/// <c>data:</c> section (and is enforced); otherwise it was inferred from the template and is only informative.
/// </summary>
internal sealed record DataShape(IReadOnlyList<DataField> Fields, bool Declared);
