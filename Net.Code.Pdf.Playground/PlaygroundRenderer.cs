using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Playground;

/// <summary>What one render gave: the PDF, or the message to show instead, and the number of records in the data.</summary>
internal sealed record PlaygroundResult(byte[]? Pdf, string? Error, int RecordCount)
{
    public bool Succeeded => Pdf is not null;
}

/// <summary>Renders the editors' text with the library, as the CLI would: the data is a JSON array of records.</summary>
internal static class PlaygroundRenderer
{
    public const string TemplateName = "template.md";

    private static readonly FileNameAssetProvider Assets = new(Samples.Assets);

    /// <summary>
    /// Renders record <paramref name="recordIndex"/> (counted from 0) of <paramref name="data"/>: a JSON array of
    /// records, or a single object. Never throws for bad input: the result carries the message.
    /// </summary>
    public static PlaygroundResult Render(string template, string data, int recordIndex, PdfConformance conformance)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(string.IsNullOrWhiteSpace(data) ? "[{}]" : data);
        }
        catch (JsonException e)
        {
            return new PlaygroundResult(null, $"Data: {e.Message}", 0);
        }

        using (document)
        {
            var root = document.RootElement;
            JsonElement[] records = root.ValueKind switch
            {
                JsonValueKind.Array => [.. root.EnumerateArray()],
                JsonValueKind.Object => [root],
                _ => [],
            };

            if (records.Length == 0 || records.Any(record => record.ValueKind != JsonValueKind.Object))
            {
                return new PlaygroundResult(null, "Data: give a JSON array of records (objects), or one object.", 0);
            }

            var index = Math.Clamp(recordIndex, 0, records.Length - 1);
            try
            {
                var parsed = DocumentTemplate.Parse(template, new TemplateOptions { Name = TemplateName, Assets = Assets });
                var pdf = parsed.Render(records[index], new RenderSettings { Conformance = conformance });
                return new PlaygroundResult(pdf, null, records.Length);
            }
            catch (DocumentTemplateException e)
            {
                return new PlaygroundResult(null, e.Message, records.Length);
            }
        }
    }
}
