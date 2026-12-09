using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Data;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Services;

/// <summary>
/// Saved connections (SQLite, passwords encrypted here and only here) and UI settings (settings.json).
/// </summary>
internal sealed class SettingsService(
    IDbContextFactory<AppDbContext> contextFactory,
    ICredentialEncryption encryption,
    IPathManager pathManager) : ISettingsService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsFilePath = pathManager.GetSettingsFilePath();

    // Guards every read-modify-write of settings.json, so concurrent saves cannot overwrite each other.
    private readonly SemaphoreSlim _fileLock = new(1, 1);

    // ── FTP Connections (Database) ──────────────────────────────────

    /// <summary>
    /// Makes the saved connections equal to <paramref name="connections"/>: existing rows are updated in place
    /// (matched by Id, else by address and user name), new ones are added, and rows not in the list are removed.
    /// </summary>
    public async Task SaveConnectionsAsync(IEnumerable<FtpConnectionEntity> connections,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connections);

        var incoming = connections.ToList();

        // Encrypt first: if DPAPI fails, nothing is written.
        var encryptedPasswords = incoming.Select(c => encryption.Encrypt(c.Password)).ToList();

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await context.FtpConnections.ToListAsync(cancellationToken).ConfigureAwait(false);
        var kept = new HashSet<FtpConnectionEntity>(ReferenceEqualityComparer.Instance);

        for (var i = 0; i < incoming.Count; i++)
        {
            var connection = incoming[i];
            var entity = FindExisting(existing, kept, connection);
            if (entity is null)
            {
                entity = new FtpConnectionEntity
                {
                    Name = connection.Name,
                    Address = connection.Address,
                    Username = connection.Username,
                    Password = encryptedPasswords[i],
                    LastUsed = connection.LastUsed,
                    Port = connection.Port,
                    EnableSsl = connection.EnableSsl,
                    UsePassive = connection.UsePassive,
                    AllowInvalidCertificates = connection.AllowInvalidCertificates
                };
                context.FtpConnections.Add(entity);
            }
            else
            {
                entity.Name = connection.Name;
                entity.Address = connection.Address;
                entity.Username = connection.Username;
                entity.Password = encryptedPasswords[i];
                entity.LastUsed = connection.LastUsed;
                entity.Port = connection.Port;
                entity.EnableSsl = connection.EnableSsl;
                entity.UsePassive = connection.UsePassive;
                entity.AllowInvalidCertificates = connection.AllowInvalidCertificates;
            }

            kept.Add(entity);
        }

        context.FtpConnections.RemoveRange(existing.Where(e => !kept.Contains(e)));

        // A single SaveChanges runs in one transaction: either all changes are stored or none.
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        StaticFileLogger.LogInformation($"Saved {incoming.Count} connections");
    }

    private static FtpConnectionEntity? FindExisting(List<FtpConnectionEntity> existing,
        HashSet<FtpConnectionEntity> kept, FtpConnectionEntity connection)
    {
        var available = existing.Where(e => !kept.Contains(e)).ToList();

        return (connection.Id > 0 ? available.Find(e => e.Id == connection.Id) : null)
               ?? available.Find(e =>
                   string.Equals(e.Address, connection.Address, StringComparison.OrdinalIgnoreCase)
                   && string.Equals(e.Username, connection.Username, StringComparison.Ordinal));
    }

    public async Task<List<FtpConnectionEntity>> LoadConnectionsAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var entities = await context.FtpConnections.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

        return entities.Select(e => new FtpConnectionEntity
        {
            Id = e.Id,
            Name = e.Name,
            Address = e.Address,
            Username = e.Username,
            Password = ReadStoredPassword(e),
            LastUsed = e.LastUsed,
            Port = e.Port,
            EnableSsl = e.EnableSsl,
            UsePassive = e.UsePassive,
            AllowInvalidCertificates = e.AllowInvalidCertificates
        }).ToList();
    }

    // Returns the plain password, or an empty string when it cannot be decrypted here (the user re-enters it).
    private string ReadStoredPassword(FtpConnectionEntity entity)
    {
        if (!encryption.TryDecrypt(entity.Password, out var password))
        {
            StaticFileLogger.LogWarning(
                $"Saved password for {entity.Address} cannot be decrypted for this Windows user; it must be entered again");
            return string.Empty;
        }

        // Versions up to 1.4 encrypted the password twice (view model and settings service).
        // Unwrap the inner layer; the next save stores it with a single layer.
        return encryption.TryDecrypt(password, out var innerPassword) && innerPassword.Length > 0
            ? innerPassword
            : password;
    }

    /// <summary>Deletes the saved connection by Id; without an Id, by address and user name.</summary>
    public async Task DeleteConnectionAsync(FtpConnectionEntity connection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var query = connection.Id > 0
            ? context.FtpConnections.Where(e => e.Id == connection.Id)
            : context.FtpConnections.Where(e => e.Address == connection.Address && e.Username == connection.Username);

        await query.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    // ── Background (settings.json) ─────────────────────────────────

    public async Task SaveBackgroundSettingAsync(string backgroundPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backgroundPath);

        var dbPath = ConvertToDbPath(backgroundPath);
        await UpdateSettingsAsync(settings => settings.BackgroundPathImage = dbPath, cancellationToken)
            .ConfigureAwait(false);

        StaticFileLogger.LogInformation($"Background path saved: {dbPath}");
    }

    public async Task<string> LoadBackgroundSettingAsync(CancellationToken cancellationToken = default)
    {
        var settings = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);

        var avaresPath = ConvertToAvaresPath(settings.BackgroundPathImage);
        StaticFileLogger.LogInformation($"Background path loaded: {avaresPath}");

        return avaresPath;
    }

    // ── Language (settings.json) ───────────────────────────────────

    public async Task SaveLanguageSettingAsync(string language, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(language);

        await UpdateSettingsAsync(settings => settings.Language = language, cancellationToken).ConfigureAwait(false);

        StaticFileLogger.LogInformation($"Language saved: {language}");
    }

    public async Task<string> LoadLanguageSettingAsync(CancellationToken cancellationToken = default)
    {
        var settings = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        StaticFileLogger.LogInformation($"Language loaded: {settings.Language}");
        return settings.Language;
    }

    // ── JSON file helpers ──────────────────────────────────────────

    private async Task<AppSettings> ReadSettingsAsync(CancellationToken cancellationToken)
    {
        await _fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ReadSettingsFileAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _fileLock.Release();
        }
    }

    // Read, change and write under one lock: two saves can no longer both start from the same old file.
    private async Task UpdateSettingsAsync(Action<AppSettings> update, CancellationToken cancellationToken)
    {
        await _fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var settings = await ReadSettingsFileAsync(cancellationToken).ConfigureAwait(false);
            update(settings);
            await WriteSettingsFileAsync(settings, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _fileLock.Release();
        }
    }

    // Must be called with _fileLock held. A missing or unreadable file means defaults; cancellation propagates.
    private async Task<AppSettings> ReadSettingsFileAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_settingsFilePath))
            return new AppSettings();

        try
        {
            var json = await File.ReadAllTextAsync(_settingsFilePath, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            StaticFileLogger.LogWarning($"settings.json cannot be read, using defaults: {ex.Message}");
            return new AppSettings();
        }
    }

    // Must be called with _fileLock held. Writes a temporary file and swaps it in, so a crash or power loss
    // mid-write leaves the previous settings.json intact instead of a truncated one.
    private async Task WriteSettingsFileAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var temporaryPath = _settingsFilePath + ".tmp";
        var json = JsonSerializer.Serialize(settings, JsonOptions);

        await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(temporaryPath, _settingsFilePath, overwrite: true);
    }

    public void Dispose()
    {
        _fileLock.Dispose();
    }

    // ── Path converters ────────────────────────────────────────────

    private static string ConvertToDbPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "/Assets/Image (3).jpg";

        if (path.StartsWith(AppConstants.AvaresPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return path.Replace(AppConstants.AvaresPrefix, "", StringComparison.OrdinalIgnoreCase);
        }

        return path.StartsWith('/') ? path : $"/{path}";
    }

    private static string ConvertToAvaresPath(string dbPath)
    {
        if (string.IsNullOrWhiteSpace(dbPath))
            return AppConstants.DefaultBackground;

        if (dbPath.StartsWith("avares://", StringComparison.OrdinalIgnoreCase))
        {
            return dbPath;
        }

        var relativePath = dbPath.TrimStart('/');

        return $"{AppConstants.AvaresPrefix}/{relativePath}";
    }
}
