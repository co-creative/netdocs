using System.Text;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.Templating.Diagnostics;

/// <summary>A fix applied in a round of <see cref="TemplateFixer"/>, with the diagnostic it resolves.</summary>
internal sealed record AppliedFix(int Round, TemplateDiagnostic Diagnostic, TemplateFix Fix);

/// <summary>
/// The result of <see cref="TemplateFixer.Apply"/>: the fixed text, the fixes applied (in order) and the diagnostics
/// of the fixed text.
/// </summary>
internal sealed record FixResult(string Text, IReadOnlyList<AppliedFix> Applied, IReadOnlyList<TemplateDiagnostic> Diagnostics)
{
    public bool Changed => Applied.Count != 0;

    public bool HasErrors => Diagnostics.Any(diagnostic => diagnostic.Severity == TemplateDiagnosticSeverity.Error);
}

/// <summary>
/// The fix loop shared by the CLI (<c>template fix</c>), the language service and agent tools: diagnose, apply the
/// safe fix of every diagnostic (with <c>includeUnsafe</c>, also the first fix of a diagnostic that has only unsafe
/// ones), diagnose again, until no fix applies or after <see cref="MaxRounds"/> rounds. Edits of one round never
/// overlap: a fix whose edits overlap an earlier one waits for the next round.
/// </summary>
internal static class TemplateFixer
{
    public const int MaxRounds = 10;

    /// <summary>The errors and warnings of <paramref name="text"/>, parsed as <see cref="DocumentTemplate"/> would.</summary>
    public static IReadOnlyList<TemplateDiagnostic> Diagnose(string text, string name, IAssetProvider assets)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return DocumentTemplate.Create(text, name, assets).Warnings.Select(warning => warning.ToDiagnostic()).ToArray();
        }
        catch (DocumentTemplateException ex)
        {
            return ex.Diagnostics.Count != 0
                ? ex.Diagnostics
                : ex.Errors.Select(error => new TemplateDiagnostic(TemplateDiagnosticSeverity.Error, TemplateDiagnostic.ErrorCode, 1, error)).ToArray();
        }
    }

    public static FixResult Apply(string text, bool includeUnsafe, Func<string, IReadOnlyList<TemplateDiagnostic>> diagnose)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(diagnose);

        var applied = new List<AppliedFix>();
        var diagnostics = diagnose(text);
        for (var round = 1; round <= MaxRounds; round++)
        {
            var source = new SourceText(text);
            var accepted = new List<(int Start, int End, TextEdit Edit)>();
            var fixes = new List<AppliedFix>();
            foreach (var diagnostic in diagnostics)
            {
                if (Choose(diagnostic, includeUnsafe) is not { } fix)
                {
                    continue;
                }

                var edits = fix.Edits
                    .Select(edit => (Start: source.Offset(edit.Line, edit.Column), End: source.Offset(edit.EndLine, edit.EndColumn), Edit: edit))
                    .ToList();
                if (edits.Any(edit => edit.End < edit.Start) ||
                    edits.Any(edit => accepted.Concat(edits.Where(other => other != edit)).Any(other => Overlaps(edit, other))))
                {
                    continue;
                }

                accepted.AddRange(edits);
                fixes.Add(new AppliedFix(round, diagnostic, fix));
            }

            if (fixes.Count == 0)
            {
                break;
            }

            text = ApplyEdits(source, accepted);
            applied.AddRange(fixes);
            diagnostics = diagnose(text);
        }

        return new FixResult(text, applied, diagnostics);
    }

    /// <summary>The fix the loop applies for <paramref name="diagnostic"/>, or <see langword="null"/>.</summary>
    internal static TemplateFix? Choose(TemplateDiagnostic diagnostic, bool includeUnsafe)
    {
        if (diagnostic.Fixes.FirstOrDefault(fix => fix.Safe) is { } safe)
        {
            return safe;
        }

        return includeUnsafe && diagnostic.Fixes.Count != 0 ? diagnostic.Fixes[0] : null;
    }

    // Two edits overlap when their ranges share text, or when both insert at the same place (their order would matter).
    private static bool Overlaps((int Start, int End, TextEdit Edit) a, (int Start, int End, TextEdit Edit) b) =>
        (a.Start < b.End && b.Start < a.End) ||
        (a.Start == b.Start && (a.Start == a.End || b.Start == b.End));

    private static string ApplyEdits(SourceText source, List<(int Start, int End, TextEdit Edit)> edits)
    {
        var builder = new StringBuilder(source.Text);
        foreach (var (start, end, edit) in edits.OrderByDescending(edit => edit.Start))
        {
            builder.Remove(start, end - start);
            builder.Insert(start, edit.NewText.Replace("\n", source.NewLine, StringComparison.Ordinal));
        }

        return builder.ToString();
    }
}
