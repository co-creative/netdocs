namespace Net.Code.Pdf.Templating.Models;

public sealed class DocumentBlockSpec
{
    public string Type { get; init; } = string.Empty;

    public string? Text { get; init; }

    public int? Level { get; init; }

    public string? Alignment { get; init; }

    public double? SpacingCm { get; init; }

    public string? ImagePath { get; init; }

    public double? WidthCm { get; init; }

    public bool? KeepAspectRatio { get; init; }

    public List<DocumentKeyValueItemSpec>? Items { get; init; }

    public List<DocumentTableColumnSpec>? Columns { get; init; }

    public List<List<string>>? Rows { get; init; }

    public bool? Zebra { get; init; }
}
