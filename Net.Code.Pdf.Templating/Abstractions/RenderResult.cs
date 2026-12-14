namespace Net.Code.Pdf.Templating.Abstractions;

internal sealed record RenderResult(IReadOnlyList<string> WrittenFiles);
