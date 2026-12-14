namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// An asset provider that reads files below a root directory and can tell whether a path stays inside it. Image paths
/// that come from record data must (<see cref="AssetLoader.ReadImage(string, string, bool)"/>).
/// </summary>
internal interface IConfinedAssetProvider
{
    /// <summary>The root for messages, with a hint how to choose another one.</summary>
    string DescribeAssetRoot();

    /// <summary>
    /// Whether <paramref name="path"/> resolves inside the root: after <c>..</c>, absolute paths, drive letters and
    /// UNC paths, and after following symbolic links that exist.
    /// </summary>
    bool IsInsideAssetRoot(string path);
}
