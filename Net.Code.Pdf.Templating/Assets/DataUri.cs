namespace Net.Code.Pdf.Templating.Assets;

/// <summary>
/// Decodes image paths that are <c>data:</c> URIs (<c>data:image/png;base64,…</c>, <c>data:image/jpeg;base64,…</c>, or
/// <c>data:image/svg+xml,…</c> as base64 or percent-encoded text), so a record can carry its own image, such as a QR
/// code.
/// </summary>
internal static class DataUri
{
    private const string SvgMediaType = "image/svg+xml";

    private static readonly string[] MediaTypes = ["image/png", "image/jpeg", "image/jpg", SvgMediaType];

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
                $"{label} is a data: URI of type '{mediaType}'; only image/png, image/jpeg and image/svg+xml are supported.");
        }

        var base64 = parameters.Skip(1).Contains("base64", StringComparer.OrdinalIgnoreCase);
        if (!base64 && mediaType.Equals(SvgMediaType, StringComparison.OrdinalIgnoreCase))
        {
            // SVG as percent-encoded text (data:image/svg+xml,%3Csvg ...): the text is the data, spaces included.
            var text = Uri.UnescapeDataString(trimmed[(comma + 1)..]);
            return text.Length != 0
                ? System.Text.Encoding.UTF8.GetBytes(text)
                : throw new InvalidOperationException($"{label} is a data: URI without data.");
        }

        if (!base64)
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
