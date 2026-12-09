using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

/// <summary>FTPS certificate handling end to end, against an in-process FTPS server with a self-signed certificate.</summary>
public sealed class FtpServiceCertificateTests : IAsyncLifetime
{
    private readonly X509Certificate2 _serverCertificate = TestCertificates.CreateSelfSigned("localhost");
    private TestDatabase _database = null!;
    private CertificateTrustStore _trustStore = null!;
    private FakeFtpsServer _server = null!;
    private FtpService _ftpService = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(CancellationToken);
        _trustStore = new CertificateTrustStore(_database.ContextFactory, TimeProvider.System);
        _server = new FakeFtpsServer(_serverCertificate);
        _ftpService = new FtpService(_trustStore, TimeProvider.System);
    }

    public async ValueTask DisposeAsync()
    {
        await _ftpService.DisposeAsync();
        await _server.DisposeAsync();
        _database.Dispose();
        _serverCertificate.Dispose();
    }

    [Fact]
    public async Task ConnectAsync_WithUntrustedSelfSignedCertificate_ThrowsWithCertificateDetails()
    {
        // Act
        var exception = await Assert.ThrowsAsync<UntrustedCertificateException>(
            () => _ftpService.ConnectAsync(CreateConfiguration(allowInvalidCertificates: false), CancellationToken));

        // Assert
        Assert.NotNull(exception.Certificate);
        Assert.Equal(_serverCertificate.GetCertHashString(HashAlgorithmName.SHA256), exception.Certificate.Thumbprint);
        Assert.Equal(_server.Port, exception.Certificate.Port);
        Assert.True(exception.Certificate.ChainUntrusted);
    }

    [Fact]
    public async Task ConnectAsync_AfterUserTrustedTheCertificate_Connects()
    {
        // Arrange
        var configuration = CreateConfiguration(allowInvalidCertificates: false);
        var rejection = await Assert.ThrowsAsync<UntrustedCertificateException>(
            () => _ftpService.ConnectAsync(configuration, CancellationToken));
        await _trustStore.TrustAsync(rejection.Certificate!, CancellationToken);

        // Act
        var connected = await _ftpService.ConnectAsync(configuration, CancellationToken);

        // Assert
        Assert.True(connected);
    }

    [Fact]
    public async Task ConnectAsync_WithAllowInvalidCertificates_ConnectsWithoutAsking()
    {
        // Act
        var connected = await _ftpService.ConnectAsync(CreateConfiguration(allowInvalidCertificates: true),
            CancellationToken);

        // Assert
        Assert.True(connected);
        Assert.Empty(await _trustStore.GetTrustedThumbprintsAsync("127.0.0.1", _server.Port, CancellationToken));
    }

    private FtpConfiguration CreateConfiguration(bool allowInvalidCertificates) => new()
    {
        FtpAddress = "127.0.0.1",
        Username = "user",
        Password = "secret",
        Port = _server.Port,
        EnableSsl = true,
        AllowInvalidCertificates = allowInvalidCertificates,
        Timeout = 10_000,
        MaxRetries = 1,
    };
}
