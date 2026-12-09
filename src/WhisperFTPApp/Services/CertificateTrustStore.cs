using Microsoft.EntityFrameworkCore;
using WhisperFTPApp.Data;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Services;

/// <summary>Keeps user-trusted server certificates in the SQLite database.</summary>
internal sealed class CertificateTrustStore(IDbContextFactory<AppDbContext> contextFactory, TimeProvider timeProvider)
    : ICertificateTrustStore
{
    public async Task<IReadOnlySet<string>> GetTrustedThumbprintsAsync(string host, int port,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);

        var normalizedHost = NormalizeHost(host);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var thumbprints = await context.TrustedCertificates
            .Where(c => c.Host == normalizedHost && c.Port == port)
            .Select(c => c.Thumbprint)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return thumbprints.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task TrustAsync(CertificateInfo certificate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        var host = NormalizeHost(certificate.Host);
        var thumbprint = certificate.Thumbprint.ToUpperInvariant();

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var alreadyTrusted = await context.TrustedCertificates
            .AnyAsync(c => c.Host == host && c.Port == certificate.Port && c.Thumbprint == thumbprint, cancellationToken)
            .ConfigureAwait(false);
        if (alreadyTrusted)
        {
            return;
        }

        context.TrustedCertificates.Add(new TrustedCertificateEntity
        {
            Host = host,
            Port = certificate.Port,
            Thumbprint = thumbprint,
            Subject = certificate.Subject,
            NotAfter = certificate.NotAfter,
            TrustedAtUtc = timeProvider.GetUtcNow().UtcDateTime,
        });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        StaticFileLogger.LogInformation(
            $"User trusted certificate for {host}:{certificate.Port}, SHA-256 {thumbprint}, subject: {certificate.Subject}");
    }

    private static string NormalizeHost(string host) => host.Trim().ToUpperInvariant();
}
