using System.Globalization;

namespace Net.Code.Pdf.Templating.Rendering;

/// <summary>Dates as the PDF format and XMP write them, always in UTC so the output doesn't depend on the machine.</summary>
internal static class PdfDates
{
    /// <summary>A PDF date: <c>D:YYYYMMDDHHmmSSZ</c>.</summary>
    public static string ToPdfDate(DateTimeOffset date)
    {
        return "D:" + date.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z";
    }

    /// <summary>An XMP (ISO 8601) date: <c>YYYY-MM-DDTHH:mm:SSZ</c>.</summary>
    public static string ToXmpDate(DateTimeOffset date)
    {
        return date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
