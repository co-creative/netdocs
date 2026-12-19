namespace Net.Code.Pdf.Templating.Diagnostics;

/// <summary>
/// A template source as lines, for diagnostic ranges and fixes: lines end at <c>\r\n</c>, <c>\r</c> or <c>\n</c> (as
/// the parser reads them), a byte order mark before line 1 isn't part of it, and columns are 1-based UTF-16 code units.
/// </summary>
internal sealed class SourceText
{
    private readonly int[] _starts;
    private readonly int[] _ends;

    public SourceText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        var starts = new List<int>();
        var ends = new List<int>();
        var start = text.Length != 0 && text[0] == '\uFEFF' ? 1 : 0;
        string? newLine = null;
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] is not ('\r' or '\n'))
            {
                continue;
            }

            starts.Add(start);
            ends.Add(i);
            var crlf = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n';
            newLine ??= crlf ? "\r\n" : text[i].ToString();
            if (crlf)
            {
                i++;
            }

            start = i + 1;
        }

        starts.Add(start);
        ends.Add(text.Length);
        _starts = [.. starts];
        _ends = [.. ends];
        NewLine = newLine ?? "\n";
    }

    public string Text { get; }

    /// <summary>The line break the source uses (its first one; <c>\n</c> without any), for inserted line breaks.</summary>
    public string NewLine { get; }

    public int LineCount => _starts.Length;

    /// <summary>The text of 1-based <paramref name="line"/>, without its line break; empty outside the source.</summary>
    public string Line(int line) =>
        line < 1 || line > LineCount ? string.Empty : Text[_starts[line - 1].._ends[line - 1]];

    /// <summary>The offset in <see cref="Text"/> of 1-based <paramref name="line"/> and <paramref name="column"/>, clamped to the line.</summary>
    public int Offset(int line, int column)
    {
        if (line < 1)
        {
            return _starts[0];
        }

        if (line > LineCount)
        {
            return Text.Length;
        }

        var index = line - 1;
        return Math.Min(_starts[index] + Math.Max(column, 1) - 1, _ends[index]);
    }

    /// <summary>The range of a line's text without its leading and trailing white space (the whole line when blank).</summary>
    public SourceRange TrimmedLine(int line)
    {
        var text = Line(line);
        var first = text.Length - text.TrimStart().Length;
        var last = text.TrimEnd().Length;
        return last <= first
            ? new SourceRange(line, 1, line, text.Length + 1)
            : new SourceRange(line, first + 1, line, last + 1);
    }
}

/// <summary>A range in a template source: 1-based lines and columns (UTF-16 code units), the end exclusive.</summary>
internal readonly record struct SourceRange(int Line, int Column, int EndLine, int EndColumn)
{
    public static SourceRange OnLine(int line, int column, int length) => new(line, column, line, column + length);

    public Abstractions.TextEdit Replace(string newText) => new(Line, Column, EndLine, EndColumn, newText);
}
