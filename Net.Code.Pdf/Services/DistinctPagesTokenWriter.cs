using System.Globalization;
using System.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace Net.Code.Pdf.Services;

/// <summary>
/// Writes every page object with a number in a comment, so no two are the same. PdfPig's writer that stores equal objects once
/// (<see cref="PdfWriterType.ObjectInMemoryDedup"/>) fails on two equal pages, which a document has when it shows the same
/// content twice.
/// </summary>
internal sealed class DistinctPagesTokenWriter : ITokenWriter
{
    private readonly TokenWriter _writer = new();
    private int _pages;

    public bool WritingPageContents
    {
        get => _writer.WritingPageContents;
        set => _writer.WritingPageContents = value;
    }

    public void WriteToken(IToken token, Stream outputStream)
    {
        _writer.WriteToken(token, outputStream);
        if (token is DictionaryToken dictionary && dictionary.TryGet(NameToken.Type, out NameToken type) && type.Equals(NameToken.Page))
        {
            outputStream.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"\n%{++_pages}\n")));
        }
    }

    public void WriteObject(long objectNumber, int generation, byte[] data, Stream outputStream) =>
        _writer.WriteObject(objectNumber, generation, data, outputStream);

    public void WriteCrossReferenceTable(
        IReadOnlyDictionary<IndirectReference, long> objectOffsets,
        IndirectReference catalogToken,
        Stream outputStream,
        IndirectReference? documentInformationReference,
        long? prevTableLocation) =>
        _writer.WriteCrossReferenceTable(objectOffsets, catalogToken, outputStream, documentInformationReference, prevTableLocation);
}
