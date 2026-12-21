namespace Net.Code.Pdf.Models;

internal readonly record struct PageRange(int Start, int End)
{
    public int Length => End - Start + 1;

    public override string ToString() => Start == End ? $"{Start}" : $"{Start}-{End}";
}
