using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.Templating.Abstractions;

/// <summary>Options for parsing a <see cref="DocumentTemplate"/>.</summary>
public sealed record TemplateOptions
{
    /// <summary>
    /// The name used in error messages. Defaults to the file name (<see cref="DocumentTemplate.Load"/>), the resource
    /// name (<see cref="DocumentTemplate.FromResource"/>) or <c>"template"</c>.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Where images and fonts come from. Defaults to the template's directory (<see cref="DocumentTemplate.Load"/>),
    /// the resources next to the template (<see cref="DocumentTemplate.FromResource"/>) or no assets at all
    /// (<see cref="DocumentTemplate.Parse"/>; <c>data:</c> URI images still work).
    /// </summary>
    public IAssetProvider? Assets { get; init; }
}
