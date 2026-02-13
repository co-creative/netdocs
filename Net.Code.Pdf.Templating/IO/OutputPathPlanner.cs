using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Net.Code.Pdf.Templating.IO;

internal static partial class OutputPathPlanner
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static IReadOnlyList<string> Plan(
        IReadOnlyList<System.Text.Json.JsonElement> records,
        string outputPath,
        string? namePattern,
        ITemplateFileSystem? fileSystem = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        fileSystem ??= new TemplateFileSystem();

        if (records.Count == 0)
        {
            throw new ArgumentException("At least one record is required.", nameof(records));
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Output path is required.", nameof(outputPath));
        }

        return records.Count == 1
            ? [ResolveSingleOutputPath(outputPath, fileSystem)]
            : ResolveBatchOutputPaths(records, outputPath, namePattern, fileSystem);
    }

    private static string ResolveSingleOutputPath(string outputPath, ITemplateFileSystem fileSystem)
    {
        var fullOutputPath = fileSystem.GetFullPath(outputPath);

        if (fileSystem.DirectoryExists(fullOutputPath))
        {
            throw new ArgumentException(
                "Single-record render requires --output to be a file path, not an existing directory.",
                nameof(outputPath));
        }

        var extension = Path.GetExtension(fullOutputPath);

        if (string.IsNullOrWhiteSpace(extension))
        {
            return $"{fullOutputPath}.pdf";
        }

        if (!extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Single-record output path extension must be .pdf.", nameof(outputPath));
        }

        return fullOutputPath;
    }

    private static IReadOnlyList<string> ResolveBatchOutputPaths(
        IReadOnlyList<System.Text.Json.JsonElement> records,
        string outputPath,
        string? namePattern,
        ITemplateFileSystem fileSystem)
    {
        if (string.IsNullOrWhiteSpace(namePattern))
        {
            throw new ArgumentException("Name pattern is required when rendering multiple records.", nameof(namePattern));
        }

        var outputDirectory = fileSystem.GetFullPath(outputPath);

        var extension = Path.GetExtension(outputDirectory);
        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Multi-record render requires --output to be a directory path, not a file path.",
                nameof(outputPath));
        }

        if (fileSystem.FileExists(outputDirectory))
        {
            throw new ArgumentException(
                "Multi-record render requires --output to be a directory path, but the provided path is an existing file.",
                nameof(outputPath));
        }

        var paths = new List<string>(records.Count);
        var unique = new HashSet<string>(PathComparer);

        for (var i = 0; i < records.Count; i++)
        {
            var record = records[i];
            var fileName = ResolveFileName(namePattern, record, i);
            var fullPath = fileSystem.GetFullPath(Path.Combine(outputDirectory, fileName));

            if (!unique.Add(fullPath))
            {
                throw new InvalidOperationException($"Duplicate output path generated: '{fullPath}'.");
            }

            paths.Add(fullPath);
        }

        return paths;
    }

    private static string ResolveFileName(string namePattern, System.Text.Json.JsonElement record, int recordIndex)
    {
        var rendered = TokenPattern().Replace(namePattern, match =>
        {
            var token = match.Groups[1].Value;
            if (!TryResolveTokenValue(record, token, out var value))
            {
                throw new InvalidOperationException(
                    $"Name pattern token '{{{token}}}' could not be resolved for record {recordIndex + 1}.");
            }

            return value;
        });

        var sanitized = SanitizeFileName(rendered);

        if (string.IsNullOrWhiteSpace(sanitized))
        {
            throw new InvalidOperationException($"Resolved output name is empty for record {recordIndex + 1}.");
        }

        if (!sanitized.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            sanitized = $"{sanitized}.pdf";
        }

        return sanitized;
    }

    private static bool TryResolveTokenValue(System.Text.Json.JsonElement source, string token, out string value)
    {
        value = string.Empty;

        if (source.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            return false;
        }

        var current = source;

        foreach (var segment in token.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (current.ValueKind != System.Text.Json.JsonValueKind.Object || !TryGetPropertyCaseInsensitive(current, segment, out current))
            {
                return false;
            }
        }

        switch (current.ValueKind)
        {
            case System.Text.Json.JsonValueKind.String:
                value = current.GetString() ?? string.Empty;
                return true;
            case System.Text.Json.JsonValueKind.Number:
                value = current.GetRawText();
                return true;
            case System.Text.Json.JsonValueKind.True:
            case System.Text.Json.JsonValueKind.False:
                value = current.GetBoolean().ToString(CultureInfo.InvariantCulture);
                return true;
            default:
                return false;
        }
    }

    private static bool TryGetPropertyCaseInsensitive(
        System.Text.Json.JsonElement element,
        string propertyName,
        out System.Text.Json.JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.NameEquals(propertyName) || property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string SanitizeFileName(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(trimmed.Length);

        foreach (var c in trimmed)
        {
            if (Array.IndexOf(invalidChars, c) >= 0 || c == '/' || c == '\\')
            {
                builder.Append('_');
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    [GeneratedRegex("\\{([A-Za-z0-9_.-]+)\\}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}
