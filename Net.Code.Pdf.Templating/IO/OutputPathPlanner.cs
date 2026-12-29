using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.IO;

internal static partial class OutputPathPlanner
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static IReadOnlyList<string> Plan(
        IReadOnlyList<JsonElement> records,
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
            ? [ResolveSingleOutputPath(outputPath, fileSystem, "Single-record render")]
            : ResolveBatchOutputPaths(records, outputPath, namePattern, fileSystem);
    }

    /// <summary>The one PDF of a merged render, whatever the number of records.</summary>
    public static string PlanMerged(string outputPath, ITemplateFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        return string.IsNullOrWhiteSpace(outputPath)
            ? throw new ArgumentException("Output path is required.", nameof(outputPath))
            : ResolveSingleOutputPath(outputPath, fileSystem, "A merged render");
    }

    /// <summary>
    /// The layout report of every output PDF: <paramref name="reportPath"/> itself for one PDF (a file path), else one
    /// file per PDF in the directory <paramref name="reportPath"/>, named after the PDF with <c>.layout.json</c>.
    /// </summary>
    public static IReadOnlyList<string> PlanReports(
        IReadOnlyList<string> outputPaths,
        string reportPath,
        ITemplateFileSystem? fileSystem = null)
    {
        ArgumentNullException.ThrowIfNull(outputPaths);
        fileSystem ??= new TemplateFileSystem();

        if (string.IsNullOrWhiteSpace(reportPath))
        {
            throw new ArgumentException("Report path is required.", nameof(reportPath));
        }

        var fullReportPath = fileSystem.GetFullPath(reportPath);
        if (outputPaths.Count == 1)
        {
            if (fileSystem.DirectoryExists(fullReportPath))
            {
                throw new ArgumentException(
                    "Single-record render requires --report to be a file path, not an existing directory.",
                    nameof(reportPath));
            }

            return [fullReportPath];
        }

        if (fileSystem.FileExists(fullReportPath))
        {
            throw new ArgumentException(
                "Multi-record render requires --report to be a directory path, not an existing file.",
                nameof(reportPath));
        }

        return outputPaths
            .Select(path => Path.Combine(fullReportPath, Path.GetFileNameWithoutExtension(path) + ".layout.json"))
            .ToArray();
    }

    /// <summary>
    /// The name of every record's document without extension, as <see cref="Plan"/> names the PDFs of a batch: from
    /// <paramref name="namePattern"/> (a trailing <c>.pdf</c> dropped), or <paramref name="defaultName"/> for a single
    /// record without a pattern, numbered for several (<c>quote-1</c>, <c>quote-2</c>); names must be unique.
    /// </summary>
    public static IReadOnlyList<string> PlanNames(IReadOnlyList<JsonElement> records, string? namePattern, string defaultName)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Count == 0)
        {
            throw new ArgumentException("At least one record is required.", nameof(records));
        }

        if (string.IsNullOrWhiteSpace(namePattern))
        {
            var name = FileNameSanitizer.Sanitize(defaultName);
            name = string.IsNullOrWhiteSpace(name) ? "document" : name;
            return records.Count == 1
                ? [name]
                : [.. Enumerable.Range(1, records.Count).Select(number => string.Create(CultureInfo.InvariantCulture, $"{name}-{number}"))];
        }

        var names = new List<string>(records.Count);
        var unique = new HashSet<string>(PathComparer);
        for (var i = 0; i < records.Count; i++)
        {
            var fileName = ResolveFileName(namePattern, records[i], i);
            var name = fileName[..^".pdf".Length];
            if (!unique.Add(name))
            {
                throw Duplicate("name", name, names.FindIndex(other => PathComparer.Equals(other, name)), i);
            }

            names.Add(name);
        }

        return names;
    }

    private static string ResolveSingleOutputPath(string outputPath, ITemplateFileSystem fileSystem, string what)
    {
        var fullOutputPath = fileSystem.GetFullPath(outputPath);

        if (fileSystem.DirectoryExists(fullOutputPath))
        {
            throw new ArgumentException(
                $"{what} requires --output to be a file path, not an existing directory.",
                nameof(outputPath));
        }

        var extension = Path.GetExtension(fullOutputPath);

        if (string.IsNullOrWhiteSpace(extension))
        {
            return $"{fullOutputPath}.pdf";
        }

        if (!extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{what} requires --output to have the extension .pdf.", nameof(outputPath));
        }

        return fullOutputPath;
    }

    private static IReadOnlyList<string> ResolveBatchOutputPaths(
        IReadOnlyList<JsonElement> records,
        string outputPath,
        string? namePattern,
        ITemplateFileSystem fileSystem)
    {
        if (string.IsNullOrWhiteSpace(namePattern))
        {
            throw new ArgumentException("Name pattern (--name) is required when rendering multiple records, such as '{invoiceNo}.pdf'.");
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
                throw Duplicate("output path", fullPath, paths.FindIndex(other => PathComparer.Equals(other, fullPath)), i);
            }

            paths.Add(fullPath);
        }

        return paths;
    }

    private static InvalidOperationException Duplicate(string what, string value, int first, int second) => new(
        $"Duplicate {what} generated: '{value}' for records {first + 1} and {second + 1}; use a field in the name pattern " +
        "that differs per record.");

    // The fields a pattern may have meant: the closest one, or those of the record that print.
    private static string FieldHint(JsonElement record, string token)
    {
        const int Shown = 10;
        var fields = Printable(record, string.Empty).ToList();
        return NameSuggestion.Find(token, fields) is { } suggestion
            ? $" Did you mean '{{{suggestion}}}'?"
            : fields.Count == 0 ? string.Empty : $" The record has: {string.Join(", ", fields.Take(Shown).Select(field => $"{{{field}}}"))}{(fields.Count > Shown ? ", ..." : string.Empty)}.";

        static IEnumerable<string> Printable(JsonElement value, string prefix) => value.ValueKind != JsonValueKind.Object
            ? []
            : value.EnumerateObject().SelectMany(property => property.Value.ValueKind switch
            {
                JsonValueKind.Object => Printable(property.Value, $"{prefix}{property.Name}."),
                JsonValueKind.Array or JsonValueKind.Null => [],
                _ => [prefix + property.Name],
            });
    }

    private static string ResolveFileName(string namePattern, JsonElement record, int recordIndex)
    {
        var rendered = TokenPattern().Replace(namePattern, match =>
        {
            var token = match.Groups[match.Groups[1].Success ? 1 : 2].Value;
            if (!TryResolveTokenValue(record, token, out var value))
            {
                throw new InvalidOperationException(
                    $"Name pattern token '{{{token}}}' could not be resolved for record {recordIndex + 1}." + FieldHint(record, token));
            }

            return value;
        });

        var sanitized = FileNameSanitizer.Sanitize(rendered.Trim());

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

    private static bool TryResolveTokenValue(JsonElement source, string token, out string value)
    {
        value = string.Empty;

        if (source.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var current = source;

        foreach (var segment in token.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (current.ValueKind != JsonValueKind.Object || !TryGetPropertyCaseInsensitive(current, segment, out current))
            {
                return false;
            }
        }

        switch (current.ValueKind)
        {
            case JsonValueKind.String:
                value = current.GetString() ?? string.Empty;
                return true;
            case JsonValueKind.Number:
                value = current.GetRawText();
                return true;
            case JsonValueKind.True:
            case JsonValueKind.False:
                value = current.GetBoolean().ToString(CultureInfo.InvariantCulture);
                return true;
            default:
                return false;
        }
    }

    private static bool TryGetPropertyCaseInsensitive(
        JsonElement element,
        string propertyName,
        out JsonElement value)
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

    // {field}, or {{ field }} as a template writes it.
    [GeneratedRegex("\\{\\{\\s*([A-Za-z0-9_.$-]+)\\s*\\}\\}|\\{([A-Za-z0-9_.$-]+)\\}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}
