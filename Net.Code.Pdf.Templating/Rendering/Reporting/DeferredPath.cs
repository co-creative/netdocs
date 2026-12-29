namespace Net.Code.Pdf.Templating.Rendering.Reporting;

/// <summary>
/// A data path worked out when it is read. Every bound value has one, but only a layout report, a check or a message reads
/// it, so an ordinary render never makes the text. It refers to the record, whose JSON the caller may dispose after the
/// render: what leaves the library holds the text instead (<see cref="SourceSegments.Settle"/>).
/// </summary>
internal abstract class DeferredPath
{
    private string? _text;

    public string Text => _text ??= Resolve();

    protected abstract string Resolve();
}
