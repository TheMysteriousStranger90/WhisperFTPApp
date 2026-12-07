using Microsoft.EntityFrameworkCore;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class CertificateTrustStoreTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private TestDatabase _database = null!;
    private CertificateTrustStore _store = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(CancellationToken);
        _store = new CertificateTrustStore(_database.ContextFactory, new FixedTimeProvider(Now));
    }

    public ValueTask DisposeAsync()
    {
        _database.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task GetTrustedThumbprintsAsync_WhenNothingIsTrusted_ReturnsEmptySet()
    {
        // Act
        var thumbprints = await _store.GetTrustedThumbprintsAsync("nas.local", 21, CancellationToken);

        // Assert
        Assert.Empty(thumbprints);
    }

    [Fact]
    public async Task GetTrustedThumbprintsAsync_AfterTrust_ReturnsThumbprintForThatHostIgnoringCase()
    {
        // Arrange
        await _store.TrustAsync(CreateCertificate("nas.local", 21, "AB12"), CancellationToken);

        // Act
        var thumbprints = await _store.GetTrustedThumbprintsAsync("NAS.Local", 21, CancellationToken);

        // Assert
        Assert.Contains("ab12", thumbprints);
    }

    [Fact]
    public async Task GetTrustedThumbprintsAsync_ForAnotherPortOrHost_DoesNotReturnTheTrustedThumbprint()
    {
        // Arrange
        await _store.TrustAsync(CreateCertificate("nas.local", 21, "AB12"), CancellationToken);

        // Act
        var otherPort = await _store.GetTrustedThumbprintsAsync("nas.local", 990, CancellationToken);
        var otherHost = await _store.GetTrustedThumbprintsAsync("other.local", 21, CancellationToken);

        // Assert
        Assert.Empty(otherPort);
        Assert.Empty(otherHost);
    }

    [Fact]
    public async Task TrustAsync_SameCertificateTwice_StoresOneRowWithTrustTime()
    {
        // Arrange
        var certificate = CreateCertificate("nas.local", 21, "AB12");

        // Act
        await _store.TrustAsync(certificate, CancellationToken);
        await _store.TrustAsync(certificate, CancellationToken);

        // Assert
        await using var context = await _database.ContextFactory.CreateDbContextAsync(CancellationToken);
        var stored = await context.TrustedCertificates.AsNoTracking().SingleAsync(CancellationToken);
        Assert.Equal(Now.UtcDateTime, stored.TrustedAtUtc);
        Assert.Equal("CN=nas.local", stored.Subject);
    }

    private static CertificateInfo CreateCertificate(string host, int port, string thumbprint) =>
        new(host, port, $"CN={host}", $"CN={host}", thumbprint, Now.UtcDateTime.AddDays(-1), Now.UtcDateTime.AddYears(1),
            NameMismatch: false, ChainUntrusted: true, Expired: false);
}
