namespace OviEtrend.Source;

/// <summary>
/// Downloads the kindergarten menu PDF from the authenticated portal.
/// </summary>
public interface IPdfFetcher
{
    /// <summary>
    /// Logs in, fetches the current menu PDF and writes it to a temp file.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Full path to the downloaded PDF.</returns>
    Task<string> FetchAsync(CancellationToken cancellationToken);
}