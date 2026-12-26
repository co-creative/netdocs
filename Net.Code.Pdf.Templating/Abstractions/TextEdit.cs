namespace Net.Code.Pdf.Templating;

/// <summary>
/// A change to the template source: the text from (<see cref="Line"/>, <see cref="Column"/>) up to
/// (<see cref="EndLine"/>, <see cref="EndColumn"/>) is replaced by <see cref="NewText"/>. Lines and
/// columns are 1-based, columns count UTF-16 code units (as editors do) and the end is exclusive; an empty range
/// inserts. A line break in <see cref="NewText"/> is written <c>\n</c>.
/// </summary>
public sealed record TextEdit
{
    internal TextEdit(int line, int column, int endLine, int endColumn, string newText)
    {
        Line = line;
        Column = column;
        EndLine = endLine;
        EndColumn = endColumn;
        NewText = newText;
    }

    /// <summary>The 1-based line where the replaced text starts.</summary>
    public int Line { get; init; }

    /// <summary>The 1-based column where it starts.</summary>
    public int Column { get; init; }

    /// <summary>The 1-based line where it ends.</summary>
    public int EndLine { get; init; }

    /// <summary>The 1-based column just after it (exclusive).</summary>
    public int EndColumn { get; init; }

    /// <summary>The text to put there.</summary>
    public string NewText { get; init; }
}
