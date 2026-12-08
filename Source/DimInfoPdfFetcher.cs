using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OviEtrend.Source;

/// <summary>
/// Fetches the menu PDF from etkeztetes.diminfo.hu:
/// 1. POSTs {listing: 1, sort_name: ...} to includes/functions/info_back.php to get
///    the document listing as JSON; picks the row whose megjelenitendo_nev contains
///    <see cref="SourceOptions.MenuNameContains"/> (e.g. "HUNGAST").
/// 2. POSTs credentials to includes/logging_in.php (returns "2" on success),
///    keeping the PHPSESSID session cookie.
/// 3. Downloads the file via includes/functions/letoltes.php?document=&lt;fajl_neve&gt;.
///
/// When <see cref="PdfCache"/> already holds the selected document, steps 2 and 3 are
/// skipped entirely — no login, no download. See <see cref="FetchAsync"/>.
/// </summary>
public class DimInfoPdfFetcher(
    IHttpClientFactory httpClientFactory,
    IOptions<SourceOptions> options,
    PdfCache cache,
    ILogger<DimInfoPdfFetcher> logger) : IPdfFetcher
{
    private readonly SourceOptions _options = options.Value;

    /// <summary>
    /// Returns the local path to the current menu PDF. The document listing is fetched
    /// first (it needs no session), so when the cache already holds that month's PDF the
    /// run performs no login and no download at all.
    /// </summary>
    public async Task<string> FetchAsync(CancellationToken cancellationToken)
    {
        var http = httpClientFactory.CreateClient(nameof(DimInfoPdfFetcher));
        http.BaseAddress = new Uri(_options.BaseUrl);

        var documentName = await FindMenuDocumentAsync(http, cancellationToken);
        logger.LogInformation("Selected menu document: {DocumentName}.", documentName);

        var cachedPath = cache.TryResolve(documentName);
        if (cachedPath is null)
        {
            logger.LogInformation("Skipping login — {DocumentName} is already cached.", documentName);
            return Path.Combine(cache.CacheDirectory, documentName);
        }

        await LoginAsync(http, cancellationToken);

        return await DownloadAsync(http, documentName, cachedPath, cancellationToken);
    }

    private async Task LoginAsync(HttpClient http, CancellationToken cancellationToken)
    {
        var loginResponse = await http.PostAsync("includes/logging_in.php",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["email"] = _options.Username,
                ["password"] = _options.Password,
            }),
            cancellationToken);

        var loginResult = (await loginResponse.Content.ReadAsStringAsync(cancellationToken)).Trim();
        if (!loginResponse.IsSuccessStatusCode || loginResult != "2")
        {
            throw new InvalidOperationException(
                $"Login failed (HTTP {(int)loginResponse.StatusCode}, response: {loginResult}).");
        }

        logger.LogInformation("Login successful.");
    }

    private async Task<string> FindMenuDocumentAsync(HttpClient http, CancellationToken cancellationToken)
    {
        var listingResponse = await http.PostAsync("includes/functions/info_back.php",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["listing"] = "1",
                ["sort_name"] = _options.SortName,
            }),
            cancellationToken);

        if (!listingResponse.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Document listing failed (HTTP {(int)listingResponse.StatusCode}).");
        }

        var listingJson = await listingResponse.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(listingJson);

        string? match = null;
        foreach (var row in document.RootElement.EnumerateArray())
        {
            var name = row.TryGetProperty("megjelenitendo_nev", out var displayName)
                ? displayName.GetString() ?? ""
                : "";
            if (name.Contains(_options.MenuNameContains, StringComparison.OrdinalIgnoreCase))
            {
                match = row.TryGetProperty("fajl_neve", out var file)
                    ? file.GetString()
                    : null;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(match))
        {
            throw new InvalidOperationException(
                $"No document containing '{_options.MenuNameContains}' found in the listing " +
                $"(sort_name={_options.SortName}).");
        }

        return match;
    }

    private async Task<string> DownloadAsync(
        HttpClient http, string documentName, string path, CancellationToken cancellationToken)
    {
        var pdf = await http.GetAsync(
            $"includes/functions/letoltes.php?document={Uri.EscapeDataString(documentName)}",
            cancellationToken);

        if (!pdf.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"PDF download failed (HTTP {(int)pdf.StatusCode}).");
        }

        var contentType = pdf.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        if (!contentType.Contains("pdf", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Downloaded content is not a PDF (content-type: {ContentType}).", contentType);
        }

        var bytes = await pdf.Content.ReadAsByteArrayAsync(cancellationToken);
        path = await cache.WriteAsync(path, bytes, cancellationToken);

        logger.LogInformation("Downloaded {Bytes} bytes ({ContentType}) to {Path}.",
            bytes.Length, contentType, path);

        return path;
    }
}