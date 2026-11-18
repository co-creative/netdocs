using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;

namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// Reads assets from the embedded resources of an assembly. A template path such as <c>fonts/Lato-Regular.ttf</c>
/// becomes the resource name <c>{prefix}.fonts.Lato-Regular.ttf</c>; folder names are also tried the way MSBuild
/// rewrites them (<c>my-fonts</c> becomes <c>my_fonts</c>), and names match case-insensitively. Rooted paths and
/// paths with <c>..</c> are never resolved.
/// </summary>
public sealed class EmbeddedResourceAssetProvider : IAssetProvider
{
    private readonly Assembly _assembly;
    private readonly string _prefix;
    private readonly Dictionary<string, string> _resourceNames;

    /// <param name="assembly">The assembly whose embedded resources hold the assets.</param>
    /// <param name="namespacePrefix">
    /// The resource name prefix of the asset folder, usually the default namespace plus the folder path
    /// (<c>MyApp.Templates</c>); <see langword="null"/> or empty means paths are full resource names.
    /// </param>
    public EmbeddedResourceAssetProvider(Assembly assembly, string? namespacePrefix = null)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        _assembly = assembly;
        _prefix = namespacePrefix?.Trim().TrimEnd('.') ?? string.Empty;
        _resourceNames = assembly.GetManifestResourceNames()
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Order(StringComparer.Ordinal).First(),
                StringComparer.OrdinalIgnoreCase);
    }

    public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        if (!TryResolve(path, out var resourceName))
        {
            return false;
        }

        stream = _assembly.GetManifestResourceStream(resourceName);
        return stream is not null;
    }

    /// <summary>The embedded resource name for <paramref name="path"/>, when the assembly has it.</summary>
    public bool TryResolve(string path, [NotNullWhen(true)] out string? resourceName)
    {
        resourceName = null;
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
        {
            return false;
        }

        var segments = path.Trim()
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => segment != ".")
            .ToArray();
        if (segments.Length == 0 || segments.Contains(".."))
        {
            return false;
        }

        var folders = segments[..^1];
        var fileName = segments[^1];
        foreach (var candidateFolders in new[] { folders, folders.Select(MangleFolderName).ToArray() })
        {
            var relative = string.Join('.', candidateFolders.Append(fileName));
            var candidate = _prefix.Length == 0 ? relative : $"{_prefix}.{relative}";
            if (_resourceNames.TryGetValue(candidate, out resourceName))
            {
                return true;
            }
        }

        return false;
    }

    public override string ToString()
    {
        var assemblyName = _assembly.GetName().Name;
        return _prefix.Length == 0
            ? $"embedded resources of {assemblyName}"
            : $"embedded resources of {assemblyName} under '{_prefix}'";
    }

    /// <summary>MSBuild's manifest resource naming for folders: an identifier per dot-separated part.</summary>
    private static string MangleFolderName(string folder)
    {
        var parts = folder.Split('.').Select(part =>
        {
            var builder = new StringBuilder(part.Length + 1);
            foreach (var character in part)
            {
                builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
            }

            if (builder.Length == 0 || char.IsDigit(builder[0]))
            {
                builder.Insert(0, '_');
            }

            return builder.ToString();
        });

        return string.Join('.', parts);
    }
}
