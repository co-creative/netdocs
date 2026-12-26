namespace Net.Code.Pdf.Templating;

/// <summary>
/// A way to resolve a diagnostic: <see cref="Edits"/> on the template source, applied together.
/// </summary>
public sealed record TemplateFix
{
    internal TemplateFix(string title, IReadOnlyList<TextEdit> edits, bool safe)
    {
        Title = title;
        Edits = edits;
        Safe = safe;
    }

    /// <summary>What the fix does, such as <c>Replace 'currncy' with 'currency'</c>.</summary>
    public string Title { get; init; }

    /// <summary>The edits, in source order; they don't overlap.</summary>
    public IReadOnlyList<TextEdit> Edits { get; init; }

    /// <summary>
    /// Whether a tool may apply the fix without asking: only a did-you-mean with a single candidate is safe. A fix with
    /// several candidates, and every fix of a warning, is unsafe: a person or agent chooses.
    /// </summary>
    public bool Safe { get; init; }
}
