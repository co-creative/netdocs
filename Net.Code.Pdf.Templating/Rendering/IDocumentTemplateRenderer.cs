using Net.Code.Pdf.Templating.Models;

namespace Net.Code.Pdf.Templating.Rendering;

public interface IDocumentTemplateRenderer
{
    void Render(DocumentTemplateSpec spec, Stream output, string? assetBaseDirectory = null);
}
