namespace WhisperFTPApp.Models;

/// <summary>
/// A server certificate that failed validation, shown to the user so they can decide whether to trust it.
/// </summary>
/// <param name="Thumbprint">SHA-256 hash of the certificate, upper-case hex without separators.</param>
public sealed record CertificateInfo(
    string Host,
    int Port,
    string Subject,
    string Issuer,
    string Thumbprint,
    DateTime NotBefore,
    DateTime NotAfter,
    bool NameMismatch,
    bool ChainUntrusted,
    bool Expired)
{
    /// <summary>The thumbprint as colon-separated byte pairs, the way browsers show fingerprints.</summary>
    public string DisplayThumbprint => string.Join(':', Thumbprint.Chunk(2).Select(pair => new string(pair)));
}
