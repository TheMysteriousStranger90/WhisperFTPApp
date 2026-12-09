using WhisperFTPApp.Constants;

namespace WhisperFTPApp.Configurations;

/// <summary>
/// The settings of one FTP session. Immutable: change a copy with <c>with { ... }</c>.
/// Checked by <see cref="Validation.FtpConnectionValidator"/> before it is built.
/// </summary>
public sealed record FtpConfiguration
{
    /// <summary>The host name or IP address (no scheme, no port).</summary>
    public required string FtpAddress { get; init; }

    public required string Username { get; init; }
    public required string Password { get; init; }
    public int Port { get; init; } = AppConstants.DefaultFtpPort;

    /// <summary>Connect timeout in milliseconds.</summary>
    public int Timeout { get; init; } = AppConstants.DefaultTimeout;

    /// <summary>Data connection timeout in milliseconds.</summary>
    public int ReadWriteTimeout { get; init; } = AppConstants.DefaultReadWriteTimeout;

    public bool EnableSsl { get; init; } = true;

    /// <summary>With <see cref="EnableSsl"/>: TLS from the first byte (ftps://, usually port 990) instead of AUTH TLS.</summary>
    public bool UseImplicitTls { get; init; }

    public bool UsePassive { get; init; } = true;
    public bool AllowInvalidCertificates { get; init; }
    public int BufferSize { get; init; } = AppConstants.DefaultBufferSize;
    public int MaxRetries { get; init; } = AppConstants.DefaultMaxRetries;

    /// <summary>Base delay between transfer retries in milliseconds; attempt n waits n times as long.</summary>
    public int RetryDelay { get; init; } = AppConstants.DefaultRetryDelay;

    // The compiler-generated ToString would print the password; this one is safe to log.
    public override string ToString() =>
        $"FtpConfiguration {{ FtpAddress = {FtpAddress}, Port = {Port}, Username = {Username}, " +
        $"EnableSsl = {EnableSsl}, UseImplicitTls = {UseImplicitTls}, UsePassive = {UsePassive} }}";
}
