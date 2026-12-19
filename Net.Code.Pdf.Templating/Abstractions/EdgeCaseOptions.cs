namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>Options of <see cref="DocumentTemplate.GenerateEdgeCases"/>.</summary>
public sealed record EdgeCaseOptions
{
    /// <summary>The default number of items of the <c>many</c> cases.</summary>
    public const int DefaultManyItems = 200;

    /// <summary>The options used when none are given: <see cref="DefaultManyItems"/> items for the <c>many</c> cases.</summary>
    public static EdgeCaseOptions Default { get; } = new();

    /// <summary>
    /// The number of items of an array's <c>many</c> case (enough for several pages); at least 2. The items repeat
    /// the base record's items in order, or the minimal item when the base has none.
    /// </summary>
    public int ManyItems { get; init; } = DefaultManyItems;
}
