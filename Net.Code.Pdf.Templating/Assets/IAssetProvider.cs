using System.Diagnostics.CodeAnalysis;

namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// Supplies the images and fonts a template refers to, by the path written in the template (or bound from the
/// record). Implementations must be safe to call from several threads at once: one parsed template renders
/// records in parallel.
/// </summary>
public interface IAssetProvider
{
    /// <summary>
    /// Opens the asset at <paramref name="path"/> for reading; returns <see langword="false"/> when there is none.
    /// The caller disposes the stream.
    /// </summary>
    bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream);
}
