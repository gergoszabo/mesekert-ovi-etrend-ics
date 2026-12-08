using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Renci.SshNet;

namespace OviEtrend.Infrastructure;

/// <summary>
/// Uploads the generated ICS file to a remote server over SSH/SFTP.
/// </summary>
public sealed class Ssh(ILogger<Ssh> logger, IOptions<SshOptions> options)
{
    private readonly SshOptions _options = options.Value;

    private static SftpClient CreateSftpClient(SshOptions options)
    {
        var connectionInfo = new ConnectionInfo(
            options.Host,
            options.Port,
            options.UserName,
            BuildAuthenticationMethods(options));
        return new SftpClient(connectionInfo);
    }

    private static AuthenticationMethod[] BuildAuthenticationMethods(SshOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.KeyPath))
        {
            var privateKey = new PrivateKeyFile(options.KeyPath, options.KeyPassphrase);
            return [new PrivateKeyAuthenticationMethod(options.UserName, [privateKey])];
        }

        return [new PasswordAuthenticationMethod(options.UserName, options.Password!)];
    }

    /// <summary>
    /// Uploads the local file to the configured remote directory.
    /// </summary>
    /// <param name="localFilePath">Absolute or relative path to the local .ics file.</param>
    /// <param name="remoteFileName">The file name in the remote directory (defaults to "menu.ics").</param>
    public async Task UploadFileAsync(string localFilePath, string remoteFileName = "menu.ics")
    {
        if (!File.Exists(localFilePath))
        {
            throw new FileNotFoundException("Local ICS file not found.", localFilePath);
        }

        // Open a fresh connection per upload: SftpClient is not thread-safe and must be
        // connected before use.
        using var client = CreateSftpClient(_options);
        await client.ConnectAsync(default);

        try
        {
            await EnsureRemoteDirectoryAsync(client, _options.RemotePath);

            var remotePath = Path.Combine(_options.RemotePath, remoteFileName);
            using var fileStream = File.OpenRead(localFilePath);
            await client.UploadFileAsync(fileStream, remotePath, default);

            logger.LogInformation(
                "SSH upload complete: {LocalPath} -> {Host}:{RemotePath}/{FileName}",
                localFilePath, _options.Host, _options.RemotePath, remoteFileName);
        }
        finally
        {
            client.Dispose();
        }
    }

    /// <summary>
    /// Uploads string content to the configured remote directory.
    /// </summary>
    /// <param name="content">The content to upload.</param>
    /// <param name="remoteFileName">The file name in the remote directory.</param>
    public async Task UploadContentAsync(string content, string remoteFileName)
    {
        using var client = CreateSftpClient(_options);
        await client.ConnectAsync(default);

        try
        {
            await EnsureRemoteDirectoryAsync(client, _options.RemotePath);

            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
            await client.UploadFileAsync(stream, Path.Combine(_options.RemotePath, remoteFileName), default);

            logger.LogInformation(
                "SSH upload complete to {Host}{RemotePath}/{FileName}",
                _options.Host, _options.RemotePath, remoteFileName);
        }
        finally
        {
            client.Dispose();
        }
    }

    private static async Task EnsureRemoteDirectoryAsync(SftpClient client, string path)
    {
        if (await client.ExistsAsync(path))
        {
            return;
        }

        // Create the missing parent directories on the remote host.
        var current = path;
        while (!string.Equals(current, "/", StringComparison.Ordinal))
        {
            current = Path.GetDirectoryName(current) ?? "/";
            if (await client.ExistsAsync(current))
            {
                break;
            }

            await client.CreateDirectoryAsync(current);
        }

        await client.CreateDirectoryAsync(path);
    }
}