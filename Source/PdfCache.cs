using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OviEtrend.Source;

/// <summary>
/// Caches downloaded menu PDFs in a local folder so repeated runs neither re-authenticate
/// nor re-download. The portal publishes the menu once a month, so the cache key is the
/// document's own file name (e.g. <c>2026_12_Óvoda.pdf</c>) — no timestamp mangling, the
/// cached file keeps the name the source page offers.
/// </summary>
public sealed class PdfCache(ILogger<PdfCache> logger, IOptions<SourceOptions> options)
{
    /// <summary>Where cached PDFs live; defaults to <c>pdf/</c> next to the app.</summary>
    public string CacheDirectory => options.Value.CacheDirectory;

    /// <summary>
    /// Resolves the local file for a remote document.
    /// Returns null when a valid copy is already cached, otherwise the path to download to.
    /// </summary>
    public string? TryResolve(string documentName)
    {
        Directory.CreateDirectory(CacheDirectory);

        var path = Path.Combine(CacheDirectory, Sanitize(documentName));
        if (!File.Exists(path))
        {
            logger.LogInformation("Cache miss for {DocumentName} ({Path}).", documentName, path);
            return path;
        }

        // An empty file means an interrupted download; never serve it as a cache hit.
        if (new FileInfo(path).Length == 0)
        {
            logger.LogWarning("Cached {DocumentName} is empty; re-downloading.", documentName);
            File.Delete(path);
            return path;
        }

        logger.LogInformation("Cache hit for {DocumentName} ({Path}, {Bytes} bytes) — skipping download.",
            documentName, path, new FileInfo(path).Length);
        return null;
    }

    /// <summary>
    /// Writes the download to a sibling temp file and renames it into place, so a failed
    /// download never leaves a half-written file at the cache path.
    /// </summary>
    public async Task<string> WriteAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        var tempPath = path + ".part";
        try
        {
            await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken);
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
            throw;
        }

        return path;
    }

    /// <summary>
    /// Keeps the file name as offered by the page, replacing only characters that are
    /// unsafe on disk or in a URL (the real name contains "Ó").
    /// </summary>
    private static string Sanitize(string documentName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = string.Concat(documentName.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c));
        return name.Trim().Length > 0 ? name.Trim() : "menu.pdf";
    }
}