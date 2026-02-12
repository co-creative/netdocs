namespace Net.Code.Pdf.Templating.Abstractions;

public sealed record RenderResult(IReadOnlyList<string> WrittenFiles);
