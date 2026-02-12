using Scriban;
using Scriban.Runtime;

namespace Net.Code.Pdf.Templating.Services;

internal sealed class ScribanTemplateProcessor
{
    public Template Parse(string templateContent, string? templateName)
    {
        if (string.IsNullOrWhiteSpace(templateContent))
        {
            throw new ArgumentException("Template content is required.", nameof(templateContent));
        }

        var template = Template.Parse(templateContent, sourceFilePath: templateName);
        if (!template.HasErrors)
        {
            return template;
        }

        var errors = string.Join(Environment.NewLine, template.Messages.Select(message => message.ToString()));
        throw new InvalidOperationException($"Template parsing failed:{Environment.NewLine}{errors}");
    }

    public string Render(Template template, System.Text.Json.JsonElement record, int recordIndex)
    {
        ArgumentNullException.ThrowIfNull(template);

        var context = new TemplateContext();
        var globals = new ScriptObject();
        globals.SetValue("record", ConvertJson(record), true);
        globals.SetValue("index", recordIndex + 1, true);

        context.PushGlobal(globals);

        try
        {
            return template.Render(context);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Template rendering failed for record {recordIndex + 1}: {ex.Message}",
                ex);
        }
    }

    private static object? ConvertJson(System.Text.Json.JsonElement element)
    {
        switch (element.ValueKind)
        {
            case System.Text.Json.JsonValueKind.Object:
            {
                var obj = new ScriptObject();
                foreach (var property in element.EnumerateObject())
                {
                    obj.SetValue(property.Name, ConvertJson(property.Value), true);
                }

                return obj;
            }
            case System.Text.Json.JsonValueKind.Array:
            {
                var array = new ScriptArray();
                foreach (var item in element.EnumerateArray())
                {
                    array.Add(ConvertJson(item));
                }

                return array;
            }
            case System.Text.Json.JsonValueKind.String:
                return element.GetString();
            case System.Text.Json.JsonValueKind.Number:
                if (element.TryGetDecimal(out var decimalValue))
                {
                    return decimalValue;
                }

                if (element.TryGetInt64(out var int64Value))
                {
                    return int64Value;
                }

                return element.GetDouble();
            case System.Text.Json.JsonValueKind.True:
                return true;
            case System.Text.Json.JsonValueKind.False:
                return false;
            case System.Text.Json.JsonValueKind.Null:
            case System.Text.Json.JsonValueKind.Undefined:
                return null;
            default:
                throw new InvalidOperationException($"Unsupported JSON value kind '{element.ValueKind}'.");
        }
    }
}
