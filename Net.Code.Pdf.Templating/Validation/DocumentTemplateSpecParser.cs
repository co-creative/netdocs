using System.Text.Json;
using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Validation;

internal static class DocumentTemplateSpecParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static DocumentTemplateSpec Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException("Template rendered an empty document specification.");
        }

        try
        {
            return JsonSerializer.Deserialize<DocumentTemplateSpec>(json, JsonOptions)
                ?? throw new InvalidOperationException("Template rendered an invalid document specification.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Template rendered invalid JSON document specification: {ex.Message}", ex);
        }
    }
}
