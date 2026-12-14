using System.Text;

namespace Net.Code.Pdf.Templating.IO;

/// <summary>
/// Makes output file names from data safe, with the same result on every OS: the Windows rules apply everywhere, so a
/// batch rendered on Linux can be copied to Windows unchanged. <see cref="Path.GetInvalidFileNameChars"/> isn't used
/// because on Linux it only contains <c>\0</c> (and <c>/</c>).
/// </summary>
internal static class FileNameSanitizer
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Whether <paramref name="c"/> is not allowed in a file name: <c>&lt; &gt; : " / \ | ? *</c> and control characters.</summary>
    public static bool IsInvalid(char c) =>
        c < ' ' || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*';

    /// <summary>
    /// A whole file name: <see cref="SanitizePart"/>, then a <c>_</c> prefix when the part before the first dot is a
    /// reserved device name (<c>CON</c>, <c>PRN</c>, <c>AUX</c>, <c>NUL</c>, <c>COM1</c>-<c>COM9</c>,
    /// <c>LPT1</c>-<c>LPT9</c>, any case).
    /// </summary>
    public static string Sanitize(string name)
    {
        var sanitized = SanitizePart(name);
        var dot = sanitized.IndexOf('.', StringComparison.Ordinal);
        var stem = (dot < 0 ? sanitized : sanitized[..dot]).TrimEnd(' ');

        return ReservedNames.Contains(stem) ? $"_{sanitized}" : sanitized;
    }

    /// <summary>
    /// Part of a file name: every invalid character (<see cref="IsInvalid"/>) becomes <c>_</c>, and trailing dots and
    /// spaces are removed.
    /// </summary>
    public static string SanitizePart(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var builder = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            builder.Append(IsInvalid(c) ? '_' : c);
        }

        return builder.ToString().TrimEnd('.', ' ');
    }
}
