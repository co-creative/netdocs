namespace Net.Code.Pdf.Templating.Models;

/// <summary>A bound piece of inline Markdown: literal text in one style, linked or not.</summary>
internal sealed class DocumentSpanSpec
{
    public string Text { get; init; } = string.Empty;

    public bool Bold { get; init; }

    public bool Italic { get; init; }

    /// <summary>Set in the code font (<c>theme.codeFontName</c>).</summary>
    public bool Code { get; init; }

    /// <summary>The URI the text links to, if any.</summary>
    public string? Link { get; init; }
}
