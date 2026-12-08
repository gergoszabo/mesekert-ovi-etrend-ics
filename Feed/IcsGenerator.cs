using System.Text;
using OviEtrend.Parsing;

namespace OviEtrend.Feed;

/// <summary>Renders parsed menu days into an RFC 5545 iCalendar feed.</summary>
public static partial class IcsGenerator
{
    /// <summary>
    /// Builds a .ics calendar with one all-day VEVENT per menu day.
    /// Events are non-recurring; the UID is derived from the date so that
    /// re-publishing the same week replaces the old event on the client.
    /// </summary>
    public static string Generate(MenuDocument document, string calendarName)
    {
        var sb = new StringBuilder();
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");

        AppendLine(sb, "BEGIN:VCALENDAR");
        AppendLine(sb, "VERSION:2.0");
        AppendLine(sb, "PRODID:-//Ovi Etrend//HU//EN");
        AppendLine(sb, "CALSCALE:GREGORIAN");
        AppendLine(sb, "METHOD:PUBLISH");
        AppendLine(sb, $"X-WR-CALNAME:{Escape(calendarName)}");
        AppendLine(sb, "X-WR-TIMEZONE:Europe/Budapest");
        AppendLine(sb, $"X-WR-CALDESC:Ovi etrend - {document.WeekStart:yyyy.MM.dd}. - {document.WeekEnd:yyyy.MM.dd}.");

        foreach (var day in document.Days)
        {
            if (day.IsEmpty) continue;

            var dtStart = day.Date.ToString("yyyyMMdd");
            var dtEnd = day.Date.AddDays(1).ToString("yyyyMMdd");
            var description = BuildDescription(day);

            AppendLine(sb, "BEGIN:VEVENT");
            AppendLine(sb, $"UID:ovi-etrend-{day.Date:yyyyMMdd}@ovi-etrend");
            AppendLine(sb, $"DTSTAMP:{stamp}");
            AppendLine(sb, $"DTSTART;VALUE=DATE:{dtStart}");
            AppendLine(sb, $"DTEND;VALUE=DATE:{dtEnd}");
            AppendLine(sb, $"SUMMARY:{Escape(FormatSummary(day))}");
            AppendLine(sb, $"DESCRIPTION:{Escape(description)}");
            AppendLine(sb, "TRANSP:TRANSPARENT");
            AppendLine(sb, "END:VEVENT");
        }

        AppendLine(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    /// <summary>
    /// Appends a content line, folding it at 75 octets as RFC 5545 requires.
    /// Continuation lines start with a single space.
    /// </summary>
    private static void AppendLine(StringBuilder sb, string line)
    {
        const int maxOctets = 75;
        var encoded = Encoding.UTF8.GetBytes(line);

        if (encoded.Length <= maxOctets)
        {
            sb.Append(line).Append("\r\n");
            return;
        }

        // Fold: first chunk without prefix, subsequent chunks prefixed with a space.
        var first = true;
        var offset = 0;
        while (offset < encoded.Length)
        {
            var available = maxOctets - (first ? 0 : 1);
            var length = Math.Min(available, encoded.Length - offset);

            // Don't split a multi-byte UTF-8 sequence: back up while the byte
            // AT offset+length is a continuation byte (0x80-0xBF), which means
            // we'd be cutting mid-character.
            while (length > 0 && offset + length < encoded.Length
                   && (encoded[offset + length] & 0xC0) == 0x80)
                length--;

            var chunk = Encoding.UTF8.GetString(encoded, offset, length);
            if (first)
            {
                sb.Append(chunk);
                first = false;
            }
            else
            {
                sb.Append("\r\n ").Append(chunk);
            }

            offset += length;
        }

        sb.Append("\r\n");
    }

    private static string FormatSummary(MenuDay day)
    {
        // Holiday days (ÜNNEPNAP / MUNKASZÜNETI NAP) get a short summary.
        if (day.Ebed.Count == 1 && (day.Ebed[0].Contains("ÜNNEPNAP") || day.Ebed[0].Contains("MUNKASZÜNETI")))
            return day.Ebed[0];

        return $"Mesekert {day.Date:MM.dd}";
    }

    /// <summary>Strips trailing allergen indicators like (1) or (1,3,7) from a food item.</summary>
    private static string StripAllergenMarkers(string text) =>
        AllergenMarkerRegex().Replace(text, "").Trim();

    [System.Text.RegularExpressions.GeneratedRegex(@"\s*\([\d,]+\)\s*$")]
    private static partial System.Text.RegularExpressions.Regex AllergenMarkerRegex();

    private static string BuildDescription(MenuDay day)
    {
        var lines = new List<string>();
        if (day.Tizorai.Count > 0)
            lines.Add("Tízórai:");
        lines.AddRange(day.Tizorai.Select(StripAllergenMarkers));
        if (day.Ebed.Count > 0)
        {
            if (lines.Count > 0) lines.Add("");
            lines.Add("Ebéd:");
            lines.AddRange(day.Ebed.Select(StripAllergenMarkers));
        }
        if (day.Uzsonna.Count > 0)
        {
            if (lines.Count > 0) lines.Add("");
            lines.Add("Uzsonna:");
            lines.AddRange(day.Uzsonna.Select(StripAllergenMarkers));
        }
        // Join with real newlines; Escape() converts them to \n per RFC 5545.
        return string.Join("\n", lines);
    }

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\")
            .Replace(";", "\\;")
            .Replace(",", "\\,")
            .Replace("\r\n", "\\n")
            .Replace("\n", "\\n");

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..(max - 1)] + "…";
}