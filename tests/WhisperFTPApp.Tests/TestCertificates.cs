using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace WhisperFTPApp.Tests;

/// <summary>Self-signed certificates for FTPS tests, like the ones home NAS devices use.</summary>
internal static class TestCertificates
{
    public static X509Certificate2 CreateSelfSigned(string hostName, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={hostName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        var sanBuilder = new SubjectAlternativeNameBuilder();
        sanBuilder.AddDnsName(hostName);
        request.CertificateExtensions.Add(sanBuilder.Build());

        using var ephemeral = request.CreateSelfSigned(notBefore, notAfter);

        // SslStream on Windows needs a certificate whose private key is not ephemeral.
        return X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), password: null);
    }

    public static X509Certificate2 CreateSelfSigned(string hostName) =>
        CreateSelfSigned(hostName, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
}
