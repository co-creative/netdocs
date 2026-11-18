namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// Decodes image paths that are <c>data:</c> URIs (<c>data:image/png;base64,…</c> or <c>data:image/jpeg;base64,…</c>),
/// so a record can carry its own image, such as a QR code.
/// </summary>
internal static class DataUri
{
    private static readonly string[] MediaTypes = ["image/png", "image/jpeg", "image/jpg"];

    public static bool IsDataUri(string? path)
    {
        return path is not null && path.TrimStart().StartsWith("data:", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The decoded payload; throws <see cref="InvalidOperationException"/> naming <paramref name="label"/>.</summary>
    public static byte[] Decode(string uri, string label)
    {
        ArgumentNullException.ThrowIfNull(uri);

        var trimmed = uri.Trim();
        var comma = trimmed.IndexOf(',', StringComparison.Ordinal);
        if (!IsDataUri(trimmed) || comma < 0)
        {
            throw new InvalidOperationException($"{label} is not a valid data: URI (expected data:image/png;base64,...).");
        }

        var parameters = trimmed[5..comma].Split(';', StringSplitOptions.TrimEntries);
        var mediaType = parameters[0];
        if (!MediaTypes.Contains(mediaType, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"{label} is a data: URI of type '{mediaType}'; only image/png and image/jpeg are supported.");
        }

        if (!parameters.Skip(1).Contains("base64", StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{label} is a data: URI without ';base64'; only base64 data is supported.");
        }

        var payload = string.Concat(trimmed[(comma + 1)..].Where(character => !char.IsWhiteSpace(character)));
        try
        {
            var bytes = Convert.FromBase64String(Uri.UnescapeDataString(payload));
            return bytes.Length != 0
                ? bytes
                : throw new InvalidOperationException($"{label} is a data: URI without data.");
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{label} is a data: URI with invalid base64 data.");
        }
    }
}
