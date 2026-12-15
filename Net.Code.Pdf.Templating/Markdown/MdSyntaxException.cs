namespace Net.Code.Pdf.Templating.Markdown;

/// <summary>A template body that can't be parsed (a misplaced or unclosed directive), at a 1-based body line.</summary>
internal sealed class MdSyntaxException(int line, string message) : Exception(message)
{
    public int Line { get; } = line;
}
