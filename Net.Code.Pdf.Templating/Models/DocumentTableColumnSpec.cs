namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentTableColumnSpec
{
    public string? Header { get; init; }

    /// <summary>
    /// Inline Markdown of a pipe table's header cell: <see cref="Header"/> as styled pieces, or <see langword="null"/>
    /// for plain text.
    /// </summary>
    public List<DocumentSpanSpec>? HeaderSpans { get; set; }

    public double? WidthCm { get; init; }

    public string? Align { get; init; }

    public DocumentTableColumnSpec Clone() => (DocumentTableColumnSpec)MemberwiseClone();
}
