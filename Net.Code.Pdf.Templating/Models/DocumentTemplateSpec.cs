using System.Globalization;

namespace Net.Code.Pdf.Templating.Models;

internal sealed class DocumentTemplateSpec
{
    public string? DocumentTitle { get; init; }

    /// <summary>The culture the record was bound with: the language of <c>hyphenate: true</c>.</summary>
    public CultureInfo Culture { get; init; } = CultureInfo.InvariantCulture;

    public DocumentPageSpec? Page { get; init; }

    public DocumentThemeSpec? Theme { get; init; }

    /// <summary>Font families declared in the template, in declaration order.</summary>
    public IReadOnlyList<DocumentFontFamilySpec> Fonts { get; init; } = [];

    /// <summary>The <c>styles</c> section, by element name (<c>h1</c>, <c>table.body</c>), case-insensitive.</summary>
    public IReadOnlyDictionary<string, DocumentStyleSpec> Styles { get; init; } =
        new Dictionary<string, DocumentStyleSpec>(StringComparer.OrdinalIgnoreCase);

    public List<DocumentBlockSpec> Blocks { get; init; } = [];

    /// <summary>The heading levels of the PDF outline (front matter <c>outline</c>); 0 for none.</summary>
    public int OutlineLevels { get; init; }
}
