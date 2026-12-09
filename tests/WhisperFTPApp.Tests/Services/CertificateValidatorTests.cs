using System.Net.Security;
using System.Security.Cryptography;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class CertificateValidatorTests
{
    private const string Host = "nas.local";
    private const int Port = 21;

    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlySet<string> NothingTrusted = new HashSet<string>();

    [Fact]
    public void Validate_WithoutPolicyErrors_Accepts()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned(Host, Now.AddDays(-1), Now.AddYears(1));
        var validator = CreateValidator(NothingTrusted);

        // Act
        var accepted = validator.Validate(certificate, SslPolicyErrors.None);

        // Assert
        Assert.True(accepted);
        Assert.Null(validator.RejectedCertificate);
    }

    [Fact]
    public void Validate_WithUntrustedSelfSignedCertificate_RejectsAndDescribesIt()
    {
        // Arrange: the old handler accepted this (UntrustedRoot was "tolerated")
        using var certificate = TestCertificates.CreateSelfSigned(Host, Now.AddDays(-1), Now.AddYears(1));
        var validator = CreateValidator(NothingTrusted);

        // Act
        var accepted = validator.Validate(certificate, SslPolicyErrors.RemoteCertificateChainErrors);

        // Assert
        Assert.False(accepted);
        var rejected = Assert.IsType<WhisperFTPApp.Models.CertificateInfo>(validator.RejectedCertificate);
        Assert.Equal(Host, rejected.Host);
        Assert.Equal(Port, rejected.Port);
        Assert.Equal(certificate.GetCertHashString(HashAlgorithmName.SHA256), rejected.Thumbprint);
        Assert.Equal($"CN={Host}", rejected.Subject);
        Assert.True(rejected.ChainUntrusted);
        Assert.False(rejected.NameMismatch);
        Assert.False(rejected.Expired);
    }

    [Fact]
    public void Validate_WithCertificateTheUserTrusted_Accepts()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned(Host, Now.AddDays(-1), Now.AddYears(1));
        var trusted = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            certificate.GetCertHashString(HashAlgorithmName.SHA256),
        };
        var validator = CreateValidator(trusted);

        // Act
        var accepted = validator.Validate(certificate, SslPolicyErrors.RemoteCertificateChainErrors);

        // Assert
        Assert.True(accepted);
    }

    [Fact]
    public void Validate_WithDifferentCertificateThanTheTrustedOne_Rejects()
    {
        // Arrange: the server's certificate changed since the user trusted it
        using var trustedCertificate = TestCertificates.CreateSelfSigned(Host, Now.AddDays(-1), Now.AddYears(1));
        using var newCertificate = TestCertificates.CreateSelfSigned(Host, Now.AddDays(-1), Now.AddYears(1));
        var validator = CreateValidator(new HashSet<string>
        {
            trustedCertificate.GetCertHashString(HashAlgorithmName.SHA256),
        });

        // Act
        var accepted = validator.Validate(newCertificate, SslPolicyErrors.RemoteCertificateChainErrors);

        // Assert
        Assert.False(accepted);
        Assert.NotNull(validator.RejectedCertificate);
    }

    [Fact]
    public void Validate_WithTrustedButExpiredCertificate_RejectsAndFlagsExpiry()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned(Host, Now.AddYears(-2), Now.AddDays(-1));
        var validator = CreateValidator(new HashSet<string>
        {
            certificate.GetCertHashString(HashAlgorithmName.SHA256),
        });

        // Act
        var accepted = validator.Validate(certificate, SslPolicyErrors.RemoteCertificateChainErrors);

        // Assert
        Assert.False(accepted);
        Assert.True(validator.RejectedCertificate?.Expired);
    }

    [Fact]
    public void Validate_WithHostNameMismatch_RejectsAndFlagsMismatch()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("other.example.com", Now.AddDays(-1), Now.AddYears(1));
        var validator = CreateValidator(NothingTrusted);

        // Act
        var accepted = validator.Validate(certificate, SslPolicyErrors.RemoteCertificateNameMismatch);

        // Assert
        Assert.False(accepted);
        Assert.True(validator.RejectedCertificate?.NameMismatch);
    }

    [Fact]
    public void Validate_WithoutCertificate_RejectsWithoutAskingTheUser()
    {
        // Arrange
        var validator = CreateValidator(NothingTrusted);

        // Act
        var accepted = validator.Validate(null, SslPolicyErrors.RemoteCertificateNotAvailable);

        // Assert
        Assert.False(accepted);
        Assert.Null(validator.RejectedCertificate);
    }

    private static CertificateValidator CreateValidator(IReadOnlySet<string> trustedThumbprints) =>
        new(Host, Port, trustedThumbprints, new FixedTimeProvider(Now));
}
