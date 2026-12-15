namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>The files a batch wrote, and the template's warnings (reported once per batch).</summary>
internal sealed record RenderResult(IReadOnlyList<string> WrittenFiles)
{
    public IReadOnlyList<TemplateWarning> Warnings { get; init; } = [];
}
