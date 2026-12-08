using System.ComponentModel.DataAnnotations;

namespace OviEtrend.Infrastructure;

/// <summary>
/// Configuration for the SSH upload provider.
/// </summary>
public class SshOptions
{
    /// <summary>The SSH host name or IP address of the target server.</summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "SSH Host is missing or empty in configuration.")]
    public required string Host { get; init; }

    /// <summary>The SSH port to connect on (defaults to 22).</summary>
    [Range(1, ushort.MaxValue, ErrorMessage = "Port must be between 1 and 65535.")]
    public int Port { get; init; } = 22;

    /// <summary>The user name to authenticate as.</summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "SSH UserName is missing or empty in configuration.")]
    public required string UserName { get; init; }

    /// <summary>
    /// The password used for authentication. Must be set if <see cref="KeyPath"/> is not.
    /// </summary>
    public string? Password { get; init; }

    /// <summary>
    /// Path to a private key file (PEM/OpenSSH format) used for authentication.
    /// Must be set if <see cref="Password"/> is not. Relative paths are resolved against
    /// the process working directory.
    /// </summary>
    public string? KeyPath { get; init; }

    /// <summary>Optional passphrase protecting the private key file.</summary>
    public string? KeyPassphrase { get; init; }

    /// <summary>
    /// The remote directory (absolute path) where the ICS file is written,
    /// e.g. <c>/var/www/html</c>. Created if it does not exist.
    /// </summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "SSH RemotePath is missing or empty in configuration.")]
    public required string RemotePath { get; init; }

    /// <summary>Validates that all required fields are populated and exactly one auth method is configured.</summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
            throw new InvalidOperationException("SSH Host is required.");

        if (string.IsNullOrWhiteSpace(UserName))
            throw new InvalidOperationException("SSH UserName is required.");

        if (string.IsNullOrWhiteSpace(RemotePath))
            throw new InvalidOperationException("SSH RemotePath is required.");

        if (string.IsNullOrWhiteSpace(Password) && string.IsNullOrWhiteSpace(KeyPath))
            throw new InvalidOperationException(
                "SSH configuration requires either Password or KeyPath to be set.");

        if (!string.IsNullOrWhiteSpace(Password) && !string.IsNullOrWhiteSpace(KeyPath))
            throw new InvalidOperationException(
                "SSH configuration must set exactly one of Password or KeyPath, not both.");
    }
}