namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// A way to resolve a diagnostic: <paramref name="Edits"/> on the template source, applied together.
/// </summary>
/// <param name="Title">What the fix does, such as <c>Replace 'currncy' with 'currency'</c>.</param>
/// <param name="Edits">The edits, in source order; they don't overlap.</param>
/// <param name="Safe">
/// Whether a tool may apply the fix without asking: only a did-you-mean with a single candidate is safe. A fix with
/// several candidates, and every fix of a warning, is unsafe: a person or agent chooses.
/// </param>
public sealed record TemplateFix(string Title, IReadOnlyList<TextEdit> Edits, bool Safe);
