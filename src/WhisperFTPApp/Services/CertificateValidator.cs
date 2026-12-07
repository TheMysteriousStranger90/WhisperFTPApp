using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Services;

/// <summary>
/// Decides whether to accept an FTPS server certificate (used when "Allow invalid certificates" is off).
/// </summary>
/// <remarks>
/// A certificate that passes the system checks is accepted. A certificate with any error (self-signed,
/// host name mismatch, expired, ...) is accepted only if the user already trusted exactly that certificate
/// for this host and port and it is still within its validity period. Otherwise it is rejected and kept in
/// <see cref="RejectedCertificate"/> so the caller can ask the user. FluentFTP calls the validation event
/// synchronously, so the trusted thumbprints are loaded before connecting.
/// </remarks>
internal sealed class CertificateValidator(
    string host,
    int port,
    IReadOnlySet<string> trustedThumbprints,
    TimeProvider timeProvider)
{
    /// <summary>The last certificate this validator rejected, or null.</summary>
    public CertificateInfo? RejectedCertificate { get; private set; }

    public bool Validate(X509Certificate? certificate, SslPolicyErrors policyErrors)
    {
        if (policyErrors == SslPolicyErrors.None)
        {
            return true;
        }

        if (certificate is null)
        {
            StaticFileLogger.LogError($"Server {host}:{port} sent no certificate ({policyErrors})");
            return false;
        }

        var info = Describe(certificate, policyErrors);

        if (trustedThumbprints.Contains(info.Thumbprint) && !info.Expired)
        {
            StaticFileLogger.LogInformation(
                $"Accepted certificate trusted by the user for {host}:{port} ({policyErrors}), SHA-256 {info.Thumbprint}");
            return true;
        }

        StaticFileLogger.LogWarning(
            $"Rejected certificate for {host}:{port}: {policyErrors}, expired: {info.Expired}, " +
            $"subject: {info.Subject}, SHA-256 {info.Thumbprint}");
        RejectedCertificate = info;
        return false;
    }

    private CertificateInfo Describe(X509Certificate certificate, SslPolicyErrors policyErrors)
    {
        if (certificate is X509Certificate2 certificate2)
        {
            return Describe(certificate2, policyErrors);
        }

        using var copy = new X509Certificate2(certificate);
        return Describe(copy, policyErrors);
    }

    private CertificateInfo Describe(X509Certificate2 certificate, SslPolicyErrors policyErrors)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var notBefore = certificate.NotBefore.ToUniversalTime();
        var notAfter = certificate.NotAfter.ToUniversalTime();

        return new CertificateInfo(
            host,
            port,
            certificate.Subject,
            certificate.Issuer,
            certificate.GetCertHashString(HashAlgorithmName.SHA256),
            notBefore,
            notAfter,
            NameMismatch: policyErrors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch),
            ChainUntrusted: policyErrors.HasFlag(SslPolicyErrors.RemoteCertificateChainErrors),
            Expired: now < notBefore || now > notAfter);
    }
}
