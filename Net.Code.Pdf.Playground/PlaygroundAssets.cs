using System.Diagnostics.CodeAnalysis;
using Net.Code.Pdf.Templating.Assets;

namespace Net.Code.Pdf.Playground;

/// <summary>
/// The playground's assets, resolved by file name only, so a template can keep the relative paths it uses in the
/// repository (<c>../fonts/Lato-Regular.ttf</c>) or simply name the file (<c>Lato-Regular.ttf</c>). Images and brand
/// files are embedded; fonts are fetched with <paramref name="fetchFont"/> the first time a template asks for one and
/// kept for the session. Opening a known font that isn't here yet fails and notes it: <see cref="WithFontsAsync{T}"/>
/// fetches what was noted and runs again.
/// </summary>
internal sealed class PlaygroundAssets(
    IReadOnlyDictionary<string, byte[]> embedded,
    IReadOnlyCollection<string> fontNames,
    Func<string, CancellationToken, Task<byte[]>> fetchFont) : IAssetProvider
{
    private readonly Dictionary<string, byte[]> _fonts = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _fontNames = new(fontNames, StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _wanted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _unavailable = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every asset a template can name: the embedded ones and the fonts, in name order.</summary>
    public IReadOnlyList<string> Names { get; } =
        [.. embedded.Keys.Concat(fontNames).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];

    public bool TryOpen(string path, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        var name = path.Replace('\\', '/').Split('/')[^1];
        byte[]? bytes;
        lock (_fonts)
        {
            if (!embedded.TryGetValue(name, out bytes) && !_fonts.TryGetValue(name, out bytes))
            {
                if (_fontNames.Contains(name) && !_unavailable.Contains(name))
                {
                    _wanted.Add(name);
                }

                return false;
            }
        }

        stream = new MemoryStream(bytes, writable: false);
        return true;
    }

    /// <summary>
    /// Runs <paramref name="run"/>; when it asked for fonts that aren't fetched yet, fetches them and runs it again, so
    /// its result sees them. A font that can't be fetched stays missing (the run reports it) and isn't asked for again.
    /// </summary>
    public async Task<T> WithFontsAsync<T>(Func<T> run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        var result = run();
        string[] wanted;
        while ((wanted = TakeWanted()).Length != 0)
        {
            await FetchAsync(wanted, cancellationToken).ConfigureAwait(false);
            result = run();
        }

        return result;
    }

    private string[] TakeWanted()
    {
        lock (_fonts)
        {
            string[] wanted = [.. _wanted.Order(StringComparer.Ordinal)];
            _wanted.Clear();
            return wanted;
        }
    }

    // Every name ends fetched or unavailable, so the loop above ends.
    private async Task FetchAsync(IEnumerable<string> names, CancellationToken cancellationToken)
    {
        foreach (var name in names)
        {
            byte[]? bytes;
            try
            {
                bytes = await fetchFont(name, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or IOException)
            {
                bytes = null;
            }

            lock (_fonts)
            {
                if (bytes is null)
                {
                    _unavailable.Add(name);
                }
                else
                {
                    _fonts[name] = bytes;
                }
            }
        }
    }

    public override string ToString() => "the playground's assets";
}
