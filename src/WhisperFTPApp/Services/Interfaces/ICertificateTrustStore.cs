using WhisperFTPApp.Models;

namespace WhisperFTPApp.Services.Interfaces;

/// <summary>Server certificates the user chose to trust, per host and port.</summary>
public interface ICertificateTrustStore
{
    /// <summary>SHA-256 thumbprints (upper-case hex) trusted for <paramref name="host"/>:<paramref name="port"/>.</summary>
    Task<IReadOnlySet<string>> GetTrustedThumbprintsAsync(string host, int port,
        CancellationToken cancellationToken = default);

    Task TrustAsync(CertificateInfo certificate, CancellationToken cancellationToken = default);
}
