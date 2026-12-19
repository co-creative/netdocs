using System.IO.Compression;
using System.Text;
using Net.Code.Pdf.Templating.Abstractions;

namespace Net.Code.Pdf.Playground;

/// <summary>
/// The playground's state in its address: <c>?sample=invoice</c> for an unchanged sample, or <c>?template=…&amp;data=…</c>
/// with the text deflated and base64url-encoded; <c>record</c> (from 1) and <c>conformance</c> (<c>pdfa-2b</c>,
/// <c>pdfa-3b</c>) when they aren't the default; <c>comments</c> (the pinned comments as JSON, deflated and
/// base64url-encoded like the text) when there are any. Unknown or undecodable parameters are ignored.
/// </summary>
internal sealed record PlaygroundLink(
    string? Sample = null,
    string? Template = null,
    string? Data = null,
    int Record = 1,
    PdfConformance Conformance = PdfConformance.None,
    IReadOnlyList<PlaygroundComment>? Comments = null)
{
    public string ToQuery()
    {
        var parameters = new List<string>();
        if (Sample is not null)
        {
            parameters.Add("sample=" + Uri.EscapeDataString(Sample));
        }
        else
        {
            parameters.Add("template=" + Encode(Template ?? string.Empty));
            parameters.Add("data=" + Encode(Data ?? string.Empty));
        }

        if (Record > 1)
        {
            parameters.Add("record=" + Record.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (Conformance != PdfConformance.None)
        {
            parameters.Add("conformance=" + ConformanceName(Conformance));
        }

        if (Comments is { Count: > 0 } comments)
        {
            parameters.Add("comments=" + Encode(PlaygroundReview.ToJson(comments)));
        }

        return "?" + string.Join('&', parameters);
    }

    public static PlaygroundLink Parse(string? query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in (query ?? string.Empty).TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
            {
                values.TryAdd(pair[..separator], Uri.UnescapeDataString(pair[(separator + 1)..]));
            }
        }

        var link = new PlaygroundLink();
        if (values.TryGetValue("sample", out var sample) && Samples.Find(sample) is not null)
        {
            link = link with { Sample = sample };
        }
        else if (values.TryGetValue("template", out var template) && TryDecode(template, out var templateText))
        {
            var dataText = values.TryGetValue("data", out var data) && TryDecode(data, out var decoded) ? decoded : "[{}]";
            link = link with { Template = templateText, Data = dataText };
        }

        if (values.TryGetValue("record", out var record) && int.TryParse(record, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= 1)
        {
            link = link with { Record = number };
        }

        if (values.TryGetValue("conformance", out var conformance))
        {
            link = link with
            {
                Conformance = conformance switch
                {
                    "pdfa-2b" => PdfConformance.PdfA2B,
                    "pdfa-3b" => PdfConformance.PdfA3B,
                    _ => PdfConformance.None,
                },
            };
        }

        if (values.TryGetValue("comments", out var encodedComments) && TryDecode(encodedComments, out var comments))
        {
            link = link with { Comments = PlaygroundReview.Parse(comments) };
        }

        return link;
    }

    public static string ConformanceName(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfA2B => "pdfa-2b",
        PdfConformance.PdfA3B => "pdfa-3b",
        _ => "none",
    };

    /// <summary>UTF-8, raw deflate, base64url without padding.</summary>
    public static string Encode(string text)
    {
        using var buffer = new MemoryStream();
        using (var deflate = new DeflateStream(buffer, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(Encoding.UTF8.GetBytes(text));
        }

        return Convert.ToBase64String(buffer.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static bool TryDecode(string encoded, out string text)
    {
        text = string.Empty;
        try
        {
            var base64 = encoded.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
            using var deflate = new DeflateStream(new MemoryStream(Convert.FromBase64String(base64)), CompressionMode.Decompress);
            using var reader = new StreamReader(deflate, Encoding.UTF8);
            text = reader.ReadToEnd();
            return true;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException)
        {
            return false;
        }
    }
}
