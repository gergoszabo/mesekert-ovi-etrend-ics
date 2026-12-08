using Microsoft.Extensions.Logging;

namespace OviEtrend.Feed;

/// <summary>Configuration for publishing the generated .ics feed.</summary>
public class FeedOptions
{
    /// <summary>Calendar name shown on the subscribing device (X-WR-CALNAME).</summary>
    public string CalendarName { get; set; } = "Ovi Etrend";

    /// <summary>Path the .ics file is written to (served by the web server / CDN).</summary>
    public string OutputPath { get; set; } = "menu.ics";
}

/// <summary>Writes the generated .ics to the configured output path.</summary>
public sealed class FeedPublisher(ILogger<FeedPublisher> logger)
{
    public async Task PublishAsync(string icsContent, string outputPath, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        await File.WriteAllTextAsync(fullPath, icsContent, cancellationToken);
        logger.LogInformation("Published ICS feed to {Path} ({Bytes} bytes)", fullPath, icsContent.Length);
    }
}