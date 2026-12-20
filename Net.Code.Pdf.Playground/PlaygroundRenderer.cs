using System.Text.Json;
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Rendering.Svg;

namespace Net.Code.Pdf.Playground;

/// <summary>What one render gave: the PDF, or the message to show instead, and the number of records in the data.</summary>
internal sealed record PlaygroundResult(byte[]? Pdf, string? Error, int RecordCount)
{
    public bool Succeeded => Pdf is not null;
}

/// <summary>
/// What one preview gave: the record's SVG pages with the shared font faces, its layout report and check results (all
/// from one layout), or the message to show instead, and the number of records in the data.
/// </summary>
internal sealed record PlaygroundPreview(SvgPreview? Preview, string? Error, int RecordCount)
{
    public bool Succeeded => Preview is not null;
}

/// <summary>Renders the editors' text with the library, as the CLI would: the data is a JSON array of records.</summary>
internal static class PlaygroundRenderer
{
    public const string TemplateName = "template.md";

    /// <summary>
    /// Renders record <paramref name="recordIndex"/> (counted from 0) of <paramref name="data"/> as a PDF: a JSON
    /// array of records, or a single object. Never throws for bad input: the result carries the message. The playground
    /// calls it only on demand (the PDF tab, Download).
    /// </summary>
    public static Task<PlaygroundResult> RenderAsync(PlaygroundAssets assets, string template, string data, int recordIndex, PdfConformance conformance) =>
        assets.WithFontsAsync(() => Render(assets, template, data, recordIndex, conformance));

    /// <summary>As <see cref="RenderAsync"/>, with the fonts <paramref name="assets"/> has now.</summary>
    public static PlaygroundResult Render(PlaygroundAssets assets, string template, string data, int recordIndex, PdfConformance conformance)
    {
        var (pdf, error, count) = WithRecord(assets, template, data, recordIndex, (parsed, record) =>
            parsed.Render(record, new RenderSettings { Conformance = conformance }));
        return new PlaygroundResult(pdf, error, count);
    }

    /// <summary>
    /// The live preview of record <paramref name="recordIndex"/>: one layout gives the SVG pages (source attributes on
    /// every text, the declared fonts' faces written once, kept in <paramref name="fontCache"/> between previews), the
    /// layout events and the check results. Never throws for bad input: the result carries the message.
    /// </summary>
    public static Task<PlaygroundPreview> PreviewAsync(PlaygroundAssets assets, string template, string data, int recordIndex, PdfConformance conformance, SvgFontFaceCache? fontCache = null) =>
        assets.WithFontsAsync(() => Preview(assets, template, data, recordIndex, conformance, fontCache));

    /// <summary>As <see cref="PreviewAsync"/>, with the fonts <paramref name="assets"/> has now.</summary>
    public static PlaygroundPreview Preview(PlaygroundAssets assets, string template, string data, int recordIndex, PdfConformance conformance, SvgFontFaceCache? fontCache = null)
    {
        var options = new SvgPaintOptions { SourceAttributes = true, SharedFonts = true, FontCache = fontCache };
        var (preview, error, count) = WithRecord(assets, template, data, recordIndex, (parsed, record) =>
            parsed.Preview(record, new RenderSettings { Conformance = conformance }, options));
        return new PlaygroundPreview(preview, error, count);
    }

    private static (T? Result, string? Error, int RecordCount) WithRecord<T>(
        PlaygroundAssets assets,
        string template,
        string data,
        int recordIndex,
        Func<DocumentTemplate, JsonElement, T> render)
        where T : class
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(string.IsNullOrWhiteSpace(data) ? "[{}]" : data);
        }
        catch (JsonException e)
        {
            return (null, $"Data: {e.Message}", 0);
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
                return (null, "Data: give a JSON array of records (objects), or one object.", 0);
            }

            var index = Math.Clamp(recordIndex, 0, records.Length - 1);
            try
            {
                var parsed = DocumentTemplate.Parse(template, new TemplateOptions { Name = TemplateName, Assets = assets });
                return (render(parsed, records[index]), null, records.Length);
            }
            catch (DocumentTemplateException e)
            {
                return (null, e.Message, records.Length);
            }
        }
    }
}
