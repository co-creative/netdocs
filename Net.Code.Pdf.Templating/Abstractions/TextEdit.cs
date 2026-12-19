namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>
/// A change to the template source: the text from (<paramref name="Line"/>, <paramref name="Column"/>) up to
/// (<paramref name="EndLine"/>, <paramref name="EndColumn"/>) is replaced by <paramref name="NewText"/>. Lines and
/// columns are 1-based, columns count UTF-16 code units (as editors do) and the end is exclusive; an empty range
/// inserts. A line break in <paramref name="NewText"/> is written <c>\n</c>.
/// </summary>
public sealed record TextEdit(int Line, int Column, int EndLine, int EndColumn, string NewText);
