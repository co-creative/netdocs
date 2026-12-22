using System.Text.Encodings.Web;
using System.Text.Json;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Templating.Checks;

/// <summary>
/// Writes check results as JSON by hand over <see cref="Utf8JsonWriter"/>: a fixed order of properties and items,
/// camelCase names, indented with <c>\n</c> line ends whatever the OS. No reflection, so it trims and runs in
/// WebAssembly. The shape is documented in <c>docs/templating/template-format.md</c> (Checks) and <c>docs/CLI.md</c>;
/// <see cref="CheckReport.Version"/> rises with every breaking change.
/// </summary>
internal static class CheckReportJson
{
    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>One record's results: <c>checkVersion</c>, <c>template</c>, then the record's properties.</summary>
    public static string Write(CheckReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return WriteJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("checkVersion", CheckReport.Version);
            writer.WriteString("template", report.Template);
            writer.WriteString("record", report.Record);
            WriteResults(writer, report, failuresOnly: false);
            writer.WriteEndObject();
        });
    }

    /// <summary>
    /// The results of a batch (<c>template check --format json</c>): <c>checkVersion</c>, <c>template</c>, one entry
    /// per record with its number (<c>record</c>, from 1) and its <c>case</c> name, and the <c>summary</c>. With
    /// <paramref name="failuresOnly"/> only the records that failed, with their failed checks; the summary counts all.
    /// </summary>
    public static string WriteBatch(string template, IReadOnlyList<CheckReport> reports, bool failuresOnly = false)
    {
        ArgumentNullException.ThrowIfNull(reports);
        return WriteJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("checkVersion", CheckReport.Version);
            writer.WriteString("template", template);
            writer.WriteStartArray("records");
            for (var i = 0; i < reports.Count; i++)
            {
                if (failuresOnly && reports[i].Passed && reports[i].Error is null)
                {
                    continue;
                }

                writer.WriteStartObject();
                writer.WriteNumber("record", i + 1);
                writer.WriteString("case", reports[i].Record);
                WriteResults(writer, reports[i], failuresOnly);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            var summary = CheckSummary.Of(reports);
            writer.WriteStartObject("summary");
            writer.WriteNumber("records", summary.Records);
            writer.WriteNumber("checks", summary.Checks);
            writer.WriteNumber("passed", summary.Passed);
            writer.WriteNumber("failed", summary.Failed);
            writer.WriteNumber("skipped", summary.Skipped);
            writer.WriteNumber("errors", summary.Errors);
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
    }

    private static void WriteResults(Utf8JsonWriter writer, CheckReport report, bool failuresOnly)
    {
        writer.WriteNumber("pages", report.PageCount);
        writer.WriteBoolean("passed", report.Passed);
        writer.WriteString("error", report.Error);
        writer.WriteStartArray("results");
        foreach (var result in failuresOnly ? report.Failures : report.Results)
        {
            writer.WriteStartObject();
            writer.WriteString("name", result.Name);
            writer.WriteString("kind", TemplateCheck.KindName(result.Kind));
            writer.WriteNumber("line", result.Line);
            writer.WriteString("outcome", OutcomeName(result.Outcome));
            writer.WriteString("message", result.Message);
            writer.WriteStartArray("failures");
            foreach (var failure in result.Failures)
            {
                writer.WriteStartObject();
                WriteNullableNumber(writer, "page", failure.Page);
                WriteNullableNumber(writer, "line", failure.Line);
                writer.WriteString("dataPath", failure.DataPath);
                writer.WriteString("message", failure.Message);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    public static string OutcomeName(CheckOutcome outcome) => outcome switch
    {
        CheckOutcome.Passed => "passed",
        CheckOutcome.Failed => "failed",
        CheckOutcome.Skipped => "skipped",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null)
    };

    private static void WriteNullableNumber(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static string WriteJson(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options))
        {
            write(writer);
        }

        stream.WriteByte((byte)'\n');
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>
/// The totals over a batch of check reports: records, checks passed, failed and skipped over all of them, and records
/// that couldn't be checked (<see cref="CheckReport.Error"/>).
/// </summary>
internal readonly record struct CheckSummary(int Records, int Checks, int Passed, int Failed, int Skipped, int Errors)
{
    /// <summary>Whether every record was checked and no check failed.</summary>
    public bool Success => Failed == 0 && Errors == 0;

    public static CheckSummary Of(IReadOnlyList<CheckReport> reports)
    {
        var results = reports.SelectMany(report => report.Results).ToList();
        return new CheckSummary(
            reports.Count,
            results.Count,
            results.Count(result => result.Outcome == CheckOutcome.Passed),
            results.Count(result => result.Outcome == CheckOutcome.Failed),
            results.Count(result => result.Outcome == CheckOutcome.Skipped),
            reports.Count(report => report.Error is not null));
    }
}
