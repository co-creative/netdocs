using System.Globalization;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Services;

namespace Net.Code.Pdf.Templating.Diagnostics;

/// <summary>
/// Turns the errors of a failed parse into <see cref="TemplateDiagnostic"/>s: the line from the error, the range of
/// the unknown name it is about (else the line's text) and, for a did-you-mean, a fix replacing the name. The names
/// and their candidates come from <see cref="NameSuggestion.Recorder"/>, not from the message text.
/// </summary>
internal static partial class TemplateErrorDiagnostics
{
    // A name may sit on a later line of its block (inlines carry their block's line): look this far, up to a blank line.
    private const int SearchLines = 50;

    public static IReadOnlyList<TemplateDiagnostic> From(
        SourceText source,
        DocumentTemplateException exception,
        IReadOnlyList<SuggestedName> names)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(names);

        var diagnostics = new List<TemplateDiagnostic>();
        foreach (var error in exception.Errors.Distinct(StringComparer.Ordinal))
        {
            var (line, message) = Locate(error, exception.Line);
            diagnostics.Add(Create(source, line, message, error, names));
        }

        return diagnostics;
    }

    /// <summary>
    /// Errors that aren't from parsing (render settings, records): each with its code and the line it names as the
    /// range (line 0, no range, when it names none). <paramref name="keepLocation"/> keeps the message as written
    /// (a record error names its record there).
    /// </summary>
    public static IReadOnlyList<TemplateDiagnostic> FromErrors(SourceText? source, IEnumerable<string> errors, string code, bool keepLocation)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var diagnostics = new List<TemplateDiagnostic>();
        foreach (var error in errors.Distinct(StringComparer.Ordinal))
        {
            var line = LineOf(error);
            var message = keepLocation ? error : Locate(error, line).Message;
            if (line is not { } number || source is null || number > source.LineCount)
            {
                diagnostics.Add(new TemplateDiagnostic(TemplateDiagnosticSeverity.Error, code, source is null ? line ?? 0 : 0, message) { Column = 0, EndColumn = 0 });
                continue;
            }

            var range = source.TrimmedLine(number);
            diagnostics.Add(new TemplateDiagnostic(TemplateDiagnosticSeverity.Error, code, number, message)
            {
                Column = range.Column,
                EndLine = range.EndLine,
                EndColumn = range.EndColumn,
            });
        }

        return diagnostics;
    }

    private static TemplateDiagnostic Create(SourceText source, int line, string message, string error, IReadOnlyList<SuggestedName> names)
    {
        line = Math.Clamp(line, 1, source.LineCount);
        var suggested = names.LastOrDefault(name => name.Candidates.Count != 0 && ContainsName(error, name.Name));
        if (suggested is not null && FindName(source, line, suggested.Name) is { } found)
        {
            var range = Expand(source, found);
            var fixes = suggested.Name.Equals(KnownNames.OldMargins, StringComparison.OrdinalIgnoreCase)
                ? MarginsFix(source, found)
                : ReferenceEquals(suggested.Candidates, KnownNames.SideMargins)
                ? SideMarginsFix(source, found)
                : suggested.Candidates.Select(candidate => new TemplateFix(
                    $"Replace '{suggested.Name}' with '{candidate}'",
                    [found.Replace(candidate)],
                    safe: suggested.Candidates.Count == 1))
                .ToArray();
            return new TemplateDiagnostic(TemplateDiagnosticSeverity.Error, TemplateDiagnostic.ErrorCode, range.Line, message)
            {
                Column = range.Column,
                EndLine = range.EndLine,
                EndColumn = range.EndColumn,
                Fixes = fixes,
            };
        }

        var undeclared = UndeclaredPath().Match(message);
        var lineRange = undeclared.Success && FindName(source, line, undeclared.Groups["path"].Value) is { } path
            ? path
            : source.TrimmedLine(line);
        line = lineRange.Line;
        return new TemplateDiagnostic(TemplateDiagnosticSeverity.Error, TemplateDiagnostic.ErrorCode, line, message)
        {
            Column = lineRange.Column,
            EndLine = lineRange.EndLine,
            EndColumn = lineRange.EndColumn,
        };
    }

    // 'marginsCm: [top, left, bottom, right]' as 'margins: [top, right, bottom, left]'; none when the line has no list of four.
    private static TemplateFix[] MarginsFix(SourceText source, SourceRange name)
    {
        var match = OldMargins().Match(source.Line(name.Line), name.Column - 1);
        if (!match.Success)
        {
            return [];
        }

        var range = SourceRange.OnLine(name.Line, name.Column, match.Length);
        var values = match.Groups["value"].Captures;
        return
        [
            new TemplateFix(
                "Replace 'marginsCm' with 'margins', in the order top, right, bottom, left",
                [range.Replace($"margins:{match.Groups["space"].Value}[{values[0].Value}, {values[3].Value}, {values[2].Value}, {values[1].Value}]")],
                safe: true),
        ];
    }

    // 'margins: [top, right, bottom, left]' with facing pages as its four keys: on lines of their own, or in a '{ }'.
    private static TemplateFix[] SideMarginsFix(SourceText source, SourceRange name)
    {
        var line = source.Line(name.Line);
        var match = MarginList().Match(line, name.Column - 1);
        if (!match.Success)
        {
            return [];
        }

        var indent = line[..(name.Column - 1)];
        var separator = string.IsNullOrWhiteSpace(indent) ? "\n" + indent : ", ";
        var range = SourceRange.OnLine(name.Line, name.Column, match.Length);
        var values = match.Groups["value"].Captures;
        return
        [
            new TemplateFix(
                "Replace 'margins' with the margins of facing pages: top, outer, bottom and inner",
                [range.Replace(string.Join(separator, KnownNames.SideMargins.Select((key, index) => $"{key}: {values[index].Value}")))],
                safe: true),
        ];
    }

    [GeneratedRegex(@"\Gmargins\s*:\s*\[\s*(?<value>[0-9.]+)\s*(?:,\s*(?<value>[0-9.]+)\s*){3}\]", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex MarginList();

    [GeneratedRegex(@"\GmarginsCm\s*:(?<space>\s*)\[\s*(?<value>[0-9.]+)\s*(?:,\s*(?<value>[0-9.]+)\s*){3}\]", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex OldMargins();

    // The first occurrence of the name as a whole word (not inside a longer name) on the line or the lines after it,
    // up to a blank line.
    private static SourceRange? FindName(SourceText source, int line, string name)
    {
        for (var current = line; current <= source.LineCount && current < line + SearchLines; current++)
        {
            var text = source.Line(current);
            if (current > line && string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var index = IndexOfWord(text, name);
            if (index >= 0)
            {
                return SourceRange.OnLine(current, index + 1, name.Length);
            }
        }

        return null;
    }

    private static bool ContainsName(string text, string name) => IndexOfWord(text, name) >= 0;

    private static int IndexOfWord(string text, string name)
    {
        if (name.Length == 0)
        {
            return -1;
        }

        for (var index = text.IndexOf(name, StringComparison.Ordinal); index >= 0; index = text.IndexOf(name, index + 1, StringComparison.Ordinal))
        {
            var end = index + name.Length;
            if ((index == 0 || !IsNameChar(text[index - 1])) && (end == text.Length || !IsNameChar(text[end])))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    // The range covers the whole dotted path the name is part of (customer.nmae), the fix only the name.
    private static SourceRange Expand(SourceText source, SourceRange name)
    {
        var text = source.Line(name.Line);
        var start = name.Column - 1;
        var end = name.EndColumn - 1;
        while (start > 0 && IsPathChar(text[start - 1]))
        {
            start--;
        }

        while (end < text.Length && IsPathChar(text[end]))
        {
            end++;
        }

        while (start < name.Column - 1 && text[start] is '.' or '-')
        {
            start++;
        }

        while (end > name.EndColumn - 1 && text[end - 1] is '.' or '-')
        {
            end--;
        }

        return new SourceRange(name.Line, start + 1, name.Line, end + 1);
    }

    private static bool IsPathChar(char c) => IsNameChar(c) || c is '.' or '-';

    /// <summary>
    /// The line of an error message, and the message without its location: <c>Markdown template parsing failed at
    /// 'x' line 3: message</c> and <c>message (in 'x' at line 3)</c> both give line 3 and <c>message</c>;
    /// <paramref name="fallback"/> (else 1) when the message names no line.
    /// </summary>
    public static (int Line, string Message) Locate(string error, int? fallback)
    {
        ArgumentNullException.ThrowIfNull(error);
        var line = fallback ?? 1;
        var message = error;
        if (Prefix().Match(message) is { Success: true } prefix)
        {
            line = int.Parse(prefix.Groups["line"].Value, CultureInfo.InvariantCulture);
            message = message[prefix.Length..];
        }

        if (Suffix().Match(message) is { Success: true } suffix)
        {
            line = int.Parse(suffix.Groups["line"].Value, CultureInfo.InvariantCulture);
            message = message[..suffix.Index];
        }
        else if (SuffixWithoutLine().Match(message) is { Success: true } bare)
        {
            message = message[..bare.Index];
        }

        return (Math.Max(1, line), message.Trim());
    }

    /// <summary>The line an error message names, or <see langword="null"/>.</summary>
    public static int? LineOf(string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var prefix = PrefixWithRecord().Match(error);
        if (prefix.Success)
        {
            return int.Parse(prefix.Groups["line"].Value, CultureInfo.InvariantCulture);
        }

        var suffix = AnySuffix().Match(error);
        return suffix.Success ? int.Parse(suffix.Groups["line"].Value, CultureInfo.InvariantCulture) : null;
    }

    [GeneratedRegex(@"^Markdown template (?:parsing|binding) failed (?:at|in) (?:'[^']*' )?(?:at )?line (?<line>\d+): ")]
    private static partial Regex Prefix();

    // As Prefix, also for an error of a record: "... at line 3 for record 2: ".
    [GeneratedRegex(@"^Markdown template (?:parsing|binding) failed (?:at|in) (?:(?:'[^']*'|template) )?(?:at )?line (?<line>\d+)(?: for record (?:'[^']*'|\d+))?: ")]
    private static partial Regex PrefixWithRecord();

    [GeneratedRegex(@" \(in '[^']*' at line (?<line>\d+)[^)]*\)\.?$")]
    private static partial Regex Suffix();

    [GeneratedRegex(@"^[A-Z][a-z ]+ '(?<path>[^']+)' is not declared in the template's data section\.")]
    private static partial Regex UndeclaredPath();

    [GeneratedRegex(@" \(in '[^']*'\)\.?$")]
    private static partial Regex SuffixWithoutLine();

    [GeneratedRegex(@"\(in '[^']*' at line (?<line>\d+)")]
    private static partial Regex AnySuffix();
}
