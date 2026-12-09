using WhisperFTPApp.Models;

namespace WhisperFTPApp.Services;

/// <summary>
/// The FTPS server presented a certificate that failed validation and that the user has not trusted.
/// <see cref="Certificate"/> describes it so the user can decide; after trusting it, connect again.
/// </summary>
public sealed class UntrustedCertificateException : Exception
{
    public UntrustedCertificateException()
        : base("The server certificate is not trusted.")
    {
    }

    public UntrustedCertificateException(string message)
        : base(message)
    {
    }

    public UntrustedCertificateException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public UntrustedCertificateException(CertificateInfo certificate, Exception? innerException)
        : base($"The certificate of {certificate?.Host}:{certificate?.Port} is not trusted.", innerException)
    {
        Certificate = certificate;
    }

    public CertificateInfo? Certificate { get; }
}
