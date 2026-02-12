namespace Net.Code.Pdf.Templating.Abstractions;

public sealed record TemplateValidationOptions(
    string TemplateContent,
    string? TemplateName,
    System.Text.Json.JsonElement? Records = null);
