using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OviEtrend;
using OviEtrend.Feed;
using OviEtrend.Infrastructure;
using OviEtrend.Parsing;
using OviEtrend.Source;
using Serilog;

// Host.CreateApplicationBuilder defaults to Production when DOTNET_ENVIRONMENT is unset,
// which would skip appsettings.development.json locally — default to Development instead.
var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
    ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
    ?? Environments.Development;
Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", environment);

var builder = Host.CreateApplicationBuilder();

builder.Configuration.AddUserSecrets(Assembly.GetExecutingAssembly(), optional: true);

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("System.Net.Http.HttpClient", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss.fff} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

try
{
    builder.Services.AddSerilog();
    builder.Services.AddSingleton(Log.Logger);

    builder.Services.AddHttpClient();
    builder.Services.AddOptions<SourceOptions>()
        .Bind(builder.Configuration.GetSection("Source"))
        .ValidateDataAnnotations()
        .ValidateOnStart();
    builder.Services.AddOptions<FeedOptions>()
        .Bind(builder.Configuration.GetSection("Feed"));

    builder.Services.AddOptions<SshOptions>()
        .Bind(builder.Configuration.GetSection("Ssh"));

    builder.Services.AddSingleton<PdfCache>();
    builder.Services.AddSingleton<IPdfFetcher, DimInfoPdfFetcher>();
    builder.Services.AddSingleton<IMenuParser, DoclingMenuParser>();
    builder.Services.AddSingleton<FeedPublisher>();
    builder.Services.AddSingleton<Ssh>();

    using IHost host = builder.Build();

    await host.StartAsync();

    var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OviEtrend");
    var fetcher = host.Services.GetRequiredService<IPdfFetcher>();
    var parser = host.Services.GetRequiredService<IMenuParser>();
    var publisher = host.Services.GetRequiredService<FeedPublisher>();
    var feedOptions = host.Services.GetRequiredService<IOptions<FeedOptions>>().Value;

    // 1. Fetch the latest menu PDF from the portal (cached: skips auth + download when
    //    the current month's PDF is already on disk).
    var pdfPath = await fetcher.FetchAsync(CancellationToken.None);
    logger.LogInformation("Menu PDF at {Path}", pdfPath);

    // 2. Parse the PDF into structured menu days.
    var document = await parser.ParseAsync(pdfPath, CancellationToken.None);
    logger.LogInformation(
        "Parsed {DayCount} days ({Start} - {End})",
        document.Days.Count, document.WeekStart, document.WeekEnd);

    // 3. Generate the ICS feed and publish it locally.
    var ics = IcsGenerator.Generate(document, feedOptions.CalendarName);
    await publisher.PublishAsync(ics, feedOptions.OutputPath, CancellationToken.None);

    // 4. Upload the ICS file to the remote server over SFTP (if SSH is configured).
    var sshOptions = host.Services.GetRequiredService<IOptions<SshOptions>>().Value;
    if (!string.IsNullOrWhiteSpace(sshOptions.Host))
    {
        sshOptions.Validate();
        var ssh = host.Services.GetRequiredService<Ssh>();
        await ssh.UploadFileAsync(feedOptions.OutputPath);
    }
    else
    {
        logger.LogInformation("SSH upload skipped (Host not configured).");
    }

    logger.LogInformation("Done.");
}
finally
{
    Log.CloseAndFlush();
}