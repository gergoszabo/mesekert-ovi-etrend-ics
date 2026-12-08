using System.Text.RegularExpressions;

namespace OviEtrend.Parsing;

/// <summary>
/// Reconstructs the menu grid from DoclingDotNet text cells.
///
/// Verified layout (2026_12_Óvoda.pdf):
/// - One page per week, landscape A4 (~842 x 595 pt), coordinates from a
///   BOTTOMLEFT origin (higher Y = higher on the page).
/// - A header row at Y ≈ 470: "Debrecen", "Óvoda" and the week range
///   "2026. 11. 30.–2026. 12. 04." — all excluded from day columns.
/// - Five day-columns (X centres ≈ 130, 280, 430, 580, 730); the rotated
///   section labels TÍZÓRAI / EBÉD / UZSONNA sit at X ≈ 50.
/// - Each column lists meals top-to-bottom inside three horizontal bands:
///     TÍZÓRAI: Y > 360   (label at Y ≈ 356, meals Y ≈ 380–415)
///     EBÉD:    255 < Y ≤ 360  (label at Y ≈ 255, meals Y ≈ 270–310)
///     UZSONNA: Y ≤ 255  (label at Y ≈ 134, meals Y ≈ 165–195)
/// - Allergen cells ("Allergének:" plus the comma list below it) and
///   nutrition figures ("EN:292", "ZS:5,6", ...) are noise and filtered out.
/// </summary>
public static partial class MenuParser
{
    private const double HeaderMinY = 425;   // header row sits at Y ≈ 470
    private const double TizoraiMinY = 360;  // above this → TÍZÓRAI band
    private const double EbedMinY = 255;     // above this (and below TizoraiMinY) → EBÉD
    private const double LabelMaxX = 85;     // rotated labels live left of this

    [GeneratedRegex(@"^\d{4}\.\s*\d{1,2}\.\s*\d{1,2}\.\s*[-–]\s*\d{4}\.\s*\d{1,2}\.\s*\d{1,2}\.$")]
    private static partial Regex WeekRangeRegex();

    // Noise: allergen/nutrition cells and the page header.
    [GeneratedRegex(@"^(Allergének|EN\s*:|ZS\s*:|TZS\s*:|FH\s*:|SZH\s*:|CK\s*:|SÓ\s*:|Debrecen|Óvoda)",
        RegexOptions.IgnoreCase)]
    private static partial Regex NoiseRegex();

    // A bare allergen list like "1,7" or "1,3,4,10" — digits and commas only.
    [GeneratedRegex(@"^\d+(,\d+)*$")]
    private static partial Regex AllergenListRegex();

    /// <summary>Parses every week page of a converted document.</summary>
    public static MenuDocument Parse(IReadOnlyList<IReadOnlyList<Cell>> pages)
    {
        DateOnly weekStart = default;
        DateOnly weekEnd = default;
        var days = new List<MenuDay>();

        foreach (var page in pages)
        {
            var header = page.FirstOrDefault(c => WeekRangeRegex().IsMatch(c.Text.Trim()));
            if (header is null) continue; // page without a week range → skip

            ParseWeekRange(header.Text.Trim(), out var start, out var end);
            if (weekStart == default)
            {
                weekStart = start;
                weekEnd = end;
            }

            // Columns are ordered left-to-right; map them to consecutive days
            // starting from the week range start (Mon–Fri for this kindergarten).
            var columns = ClusterColumns(page);
            for (var i = 0; i < columns.Count; i++)
            {
                var date = start.AddDays(i);
                var (tizorai, ebed, uzsonna) = SplitBands(columns[i]);
                days.Add(new MenuDay
                {
                    Date = date,
                    Tizorai = tizorai,
                    Ebed = ebed,
                    Uzsonna = uzsonna,
                });
            }
        }

        // Report the full span covered by the document (first page's start to
        // last page's end), not just one week.
        var lastEnd = days.Count > 0 ? days[^1].Date : weekEnd;
        return new MenuDocument
        {
            WeekStart = weekStart,
            WeekEnd = lastEnd > weekEnd ? lastEnd : weekEnd,
            Days = days,
        };
    }

    private static void ParseWeekRange(string text, out DateOnly start, out DateOnly end)
    {
        var match = WeekRangeRegex().Match(text);
        if (!match.Success)
        {
            start = end = default;
            return;
        }

        var parts = Regex.Split(match.Value, @"\s*[-–]\s*");
        start = ParseDate(parts[0]);
        end = ParseDate(parts[1]);
    }

    private static DateOnly ParseDate(string fragment)
    {
        var numbers = Regex.Matches(fragment, @"\d+").Select(m => int.Parse(m.Value)).ToArray();
        return new DateOnly(numbers[0], numbers[1], numbers[2]);
    }

    /// <summary>
    /// Clusters the page's meal cells into left-to-right day-columns.
    /// Column gutters are wide (~60pt) while within-column spacing is small,
    /// so a gap threshold on X centres separates them reliably.
    /// </summary>
    private static List<List<Cell>> ClusterColumns(IReadOnlyList<Cell> cells)
    {
        var candidates = cells
            .Where(c => IsMealCell(c))
            .Select(c => (Cell: c, Centre: (c.X + c.X1) / 2))
            .OrderBy(t => t.Centre)
            .ToList();

        var columns = new List<List<Cell>>();
        var current = new List<Cell>();
        double lastCentre = double.NegativeInfinity;

        foreach (var (cell, centre) in candidates)
        {
            if (centre - lastCentre > 45 && current.Count > 0)
            {
                columns.Add(current);
                current = [];
            }

            current.Add(cell);
            lastCentre = centre;
        }

        if (current.Count > 0) columns.Add(current);
        return columns;
    }

    private static bool IsMealCell(Cell c)
    {
        var text = c.Text.Trim();
        if (text.Length < 2) return false;
        if (c.Y > HeaderMinY) return false;          // header row
        if (c.X <= LabelMaxX) return false;          // rotated section labels
        if (NoiseRegex().IsMatch(text)) return false;
        if (AllergenListRegex().IsMatch(text)) return false; // bare "1,7" lists
        return true;
    }

    /// <summary>Splits one column's cells into the three meal bands by Y.</summary>
    private static (List<string> Tizorai, List<string> Ebed, List<string> Uzsonna) SplitBands(
        IReadOnlyList<Cell> column)
    {
        var ordered = column.OrderByDescending(c => c.Y).ToList();

        var tizorai = ordered.Where(c => c.Y > TizoraiMinY).Select(c => c.Text.Trim()).ToList();
        var ebed = ordered
            .Where(c => c.Y <= TizoraiMinY && c.Y > EbedMinY)
            .Select(c => c.Text.Trim())
            .ToList();
        var uzsonna = ordered.Where(c => c.Y <= EbedMinY).Select(c => c.Text.Trim()).ToList();

        return (tizorai, ebed, uzsonna);
    }

    /// <summary>A text cell with page coordinates (BOTTOMLEFT origin, points).</summary>
    public sealed record Cell(string Text, double X, double X1, double Y);
}