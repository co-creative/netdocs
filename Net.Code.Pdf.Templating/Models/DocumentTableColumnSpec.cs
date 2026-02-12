namespace Net.Code.Pdf.Templating.Models;

public sealed class DocumentTableColumnSpec
{
    public string? Header { get; init; }

    public double? WidthCm { get; init; }

    public string? Align { get; init; }
}
