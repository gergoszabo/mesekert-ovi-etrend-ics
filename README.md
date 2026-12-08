# ovi-etrend

**Ovi Etrend** (Hungarian: *óvoda* = kindergarten, *étrend* = menu/dietary offerings).
Converts the kindergarten's weekly menu (PDF) into an `.ics` calendar feed, so the
week's meals show up in the iPhone Calendar app and refresh automatically.

Pipeline:

```
authenticated site ──PDF──▶ DoclingDotNet ──▶ day grid ──▶ one VEVENT per day ──▶ menu.ics ──▶ iPhone subscribes
```

## Status

**Pipeline is complete and working end-to-end.** Verified against the real portal
and a real PDF (`2026_12_Óvoda.pdf`):

```
Login successful → selected 2026_12_Óvoda.pdf → downloaded 1.2 MB
→ parsed 25 days (2026-11-30 – 2027-01-01), 238 menu items, 0 noise
→ published menu.ics (25 VEVENTs, RFC 5545 valid)
```

Remaining work is deployment only (see [Deploy](#deploy-tbd)).

## What it does

1. **Fetches** the current weekly menu PDF from <https://etkeztetes.diminfo.hu/>.
   The listing is read from `includes/functions/info_back.php` (`listing=1&sort_name=5É1Ó`)
   and the row whose `megjelenitendo_nev` contains `HUNGAST` is selected. The PDF is then
   downloaded via `includes/functions/letoltes.php?document=<id>` after logging in
   (e-mail + password POSTed to `includes/logging_in.php`, response `2` = success,
   `PHPSESSID` cookie kept).
   Downloads are **cached in `pdf/` under the portal's own file name** (e.g.
   `pdf/2026_12_Óvoda.pdf`) — because the menu is published once a month, a cache hit
   skips both the login and the download. Only the listing request is still needed to
   learn which month is current.
2. **Parses** the PDF with [DoclingDotNet](https://github.com/sparkeh9/DoclingDotNet)
   (coordinate-based, not Markdown export): each page's `TextlineCells` carry text plus
   bounding rectangles, from which the day grid is reconstructed — 5 week pages, 5
   day-columns per page, 3 meal bands (TÍZÓRAI / EBÉD / UZSONNA).
3. **Normalizes** entries into per-day menu lists, mapping columns positionally to
   Mon–Fri dates from the week-range header. Allergen/nutrition noise and holidays
   (`ÜNNEPNAP`, `MUNKASZÜNETI NAP`) are handled.
4. **Publishes** a static `menu.ics` feed that the iPhone subscribes to as a
   **calendars-only** URL. The phone then fetches and refreshes it on its own schedule.

## Verified layout (2026_12_Óvoda.pdf)

- One page per week, landscape A4 (~842 × 595 pt), coordinates from a **BOTTOMLEFT**
  origin (higher Y = higher on the page).
- Header row at Y ≈ 470: "Debrecen", "Óvoda" and the week range
  `2026. 11. 30.–2026. 12. 04.` — excluded from day columns.
- Five day-columns (X centres ≈ 130, 280, 430, 580, 730); rotated section labels
  TÍZÓRAI / EBÉD / UZSONNA sit at X ≈ 50.
- Meal bands per column: TÍZÓRAI (Y > 360), EBÉD (255 < Y ≤ 360), UZSONNA (Y ≤ 255).
- Noise filtered: `Allergének:` lists, bare allergen codes (`1,7,10,12`), nutrition
  figures (`EN:292`, `ZS:5,6`, `TZS:`, `FH:`, `SZH:`, `CK:`, `SÓ:`).

## Non-goals (for now)

- No interactive UI — CLI/batch job + published feed only.
- No push notifications; iOS subscription polling is enough.
- No editing/backfilling past days.

## Resolved decisions

- **Source & auth** — etkeztetes.diminfo.hu, form login via
  `includes/logging_in.php` (email/password → PHPSESSID session cookie).
  Credentials live in `appsettings.Development.json` (later: User Secrets).
- **Caching** — downloads land in `pdf/` under the portal's own document name, so the
  monthly menu is only fetched once a month and repeat runs skip auth entirely. The
  listing request (which needs no session) decides which month is current, so a new
  month's upload is picked up automatically. Writes go to a `.part` file first and are
  renamed into place, and empty files are treated as cache misses.
- **Menu document selection** — listing via
  `info_back.php` (`listing=1&sort_name=5É1Ó`), match the row whose
  `megjelenitendo_nev` contains `HUNGAST`, download via
  `letoltes.php?document=<fajl_neve>` (e.g. `2026_12_Óvoda.pdf`).
- **Parsing** — coordinate-based reconstruction from DoclingDotNet `TextlineCells`
  (bounding rectangles), not Markdown export (which loses the grid).
- **Events** — all-day, one-off VEVENTs per day (not recurring); meals in
  `DESCRIPTION`; stable date-derived UIDs so re-publishing replaces cleanly.
- **ICS writer** — hand-rolled (RFC 5545 VCALENDAR/VEVENT is simple; CRLF line
  endings, 75-octet line folding, `\n` inside descriptions).

## Tech

- .NET (net11.0), console app via `Microsoft.Extensions.Hosting`
- [DoclingDotNet](https://github.com/sparkeh9/DoclingDotNet) for PDF → text cells
- Serilog for logging, `Microsoft.Extensions.Options` for config (same layout as debmenu)

## Project layout

```
ovi-etrend/
├── Program.cs                     # host wiring: fetch → parse → generate → publish
├── OviEtrend.csproj
├── appsettings.json               # Source + Feed options
├── appsettings.Development.json   # real credentials (gitignored)
├── pdf/                           # cached menu PDFs (gitignored)
├── Source/                        # IPdfFetcher, DimInfoPdfFetcher, PdfCache, SourceOptions
├── Parsing/                       # DoclingMenuParser, MenuParser, MenuModels
└── Feed/                          # IcsGenerator, FeedPublisher, FeedOptions
```

## ICS notes

- All-day events per day: `DTSTART;VALUE=DATE:YYYYMMDD` (+ `DTEND` next day) —
  simplest and renders cleanly on iOS.
- Each day gets one `VEVENT` with the day's meals in `DESCRIPTION` (CRLF line endings,
  `\n` inside the description, commas/semicolons escaped per RFC 5545).
- Include `PRODID`, `VERSION:2.0`, `X-WR-CALNAME` (calendar name shown on the phone)
  and a date-derived `UID` per event for stable identity.
- Feed should be served as `text/calendar; charset=utf-8` with appropriate caching
  headers so iOS refreshes promptly.
- iOS subscribes via *Settings → Calendar → Accounts → Add Subscribed Calendar*.

## Run

```bash
dotnet run            # local: fetch → parse → publish menu.ics
```

## Deploy (TBD)

Scheduled job (cron / cloud scheduler) runs the app; it uploads `menu.ics` to the
feed URL. iPhone subscription points at that URL and never needs changes.

Open questions for deployment:
- **Feed hosting** — S3 + CDN like debmenu, or something else? Served as
  `text/calendar; charset=utf-8` with caching headers so iOS refreshes promptly.
- **Refresh cadence** — how often the job runs (cron / scheduled job, nightly?).
- **Multi-kindergarten support?** (ovi suggests one, but keep it open?)