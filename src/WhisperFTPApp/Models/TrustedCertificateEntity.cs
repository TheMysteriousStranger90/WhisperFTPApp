namespace WhisperFTPApp.Models;

/// <summary>A server certificate the user explicitly trusted for one host and port (trust on first use).</summary>
public sealed class TrustedCertificateEntity
{
    public int Id { get; set; }

    /// <summary>Upper-case host name or IP address.</summary>
    public required string Host { get; set; }

    public int Port { get; set; }

    /// <summary>SHA-256 hash of the certificate, upper-case hex without separators.</summary>
    public required string Thumbprint { get; set; }

    public required string Subject { get; set; }

    public DateTime NotAfter { get; set; }

    public DateTime TrustedAtUtc { get; set; }
}
