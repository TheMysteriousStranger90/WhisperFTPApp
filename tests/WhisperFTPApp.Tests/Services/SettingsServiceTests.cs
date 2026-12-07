using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Data;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

/// <summary>
/// Runs <see cref="SettingsService"/> against a real SQLite file created by the app's own migrations,
/// real DPAPI encryption and a settings.json in a temporary directory.
/// </summary>
public sealed class SettingsServiceTests : IAsyncLifetime
{
    private static readonly DateTime LastUsed = new(2026, 1, 15, 10, 30, 0, DateTimeKind.Unspecified);

    private readonly TempDirectory _directory = new();
    private readonly CredentialEncryptionService _encryption = new();
    private IDbContextFactory<AppDbContext> _contextFactory = null!;
    private SettingsService _service = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var pathManager = new TestPathManager(_directory.Path);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={pathManager.GetDatabasePath()}")
            .Options;
        _contextFactory = new PooledDbContextFactory<AppDbContext>(options);

        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        await context.Database.MigrateAsync(CancellationToken);

        _service = new SettingsService(_contextFactory, _encryption, pathManager);
    }

    public ValueTask DisposeAsync()
    {
        _service.Dispose();
        _directory.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task LoadConnectionsAsync_AfterSave_ReturnsSavedConnectionsWithDecryptedPasswords()
    {
        // Arrange
        FtpConnectionEntity[] connections =
        [
            CreateConnection("Home NAS", "ftp://192.168.1.10", "admin", "nas-secret"),
            CreateConnection("Work", "ftp.example.com", "bohdan", "work-secret"),
        ];
        await _service.SaveConnectionsAsync(connections, CancellationToken);

        // Act
        var loaded = await _service.LoadConnectionsAsync(CancellationToken);

        // Assert
        Assert.Equal(2, loaded.Count);
        var home = Assert.Single(loaded, c => c.Address == "ftp://192.168.1.10");
        Assert.Equal("Home NAS", home.Name);
        Assert.Equal("admin", home.Username);
        Assert.Equal("nas-secret", home.Password);
        Assert.Equal(LastUsed, home.LastUsed);
        Assert.Equal("work-secret", Assert.Single(loaded, c => c.Address == "ftp.example.com").Password);
    }

    [Fact]
    public async Task SaveConnectionsAsync_StoresPasswordsEncryptedWithASingleLayer()
    {
        // Arrange
        FtpConnectionEntity[] connections = [CreateConnection("Home NAS", "ftp://192.168.1.10", "admin", "nas-secret")];

        // Act
        await _service.SaveConnectionsAsync(connections, CancellationToken);

        // Assert
        var stored = await ReadStoredPasswordAsync();
        Assert.NotEqual("nas-secret", stored);
        Assert.True(_encryption.TryDecrypt(stored, out var decrypted));
        Assert.Equal("nas-secret", decrypted);
    }

    [Fact]
    public async Task LoadConnectionsAsync_WithPasswordEncryptedTwiceByOlderVersions_ReturnsPlainPassword()
    {
        // Arrange: versions up to 1.4 encrypted in the view model and again in the settings service
        await InsertStoredConnectionAsync(_encryption.Encrypt(_encryption.Encrypt("nas-secret")));

        // Act
        var loaded = await _service.LoadConnectionsAsync(CancellationToken);

        // Assert
        Assert.Equal("nas-secret", Assert.Single(loaded).Password);
    }

    [Fact]
    public async Task SaveConnectionsAsync_AfterLoadingDoubleEncryptedPassword_RewritesItWithASingleLayer()
    {
        // Arrange
        await InsertStoredConnectionAsync(_encryption.Encrypt(_encryption.Encrypt("nas-secret")));
        var loaded = await _service.LoadConnectionsAsync(CancellationToken);

        // Act
        await _service.SaveConnectionsAsync(loaded, CancellationToken);

        // Assert
        Assert.True(_encryption.TryDecrypt(await ReadStoredPasswordAsync(), out var decrypted));
        Assert.Equal("nas-secret", decrypted);
    }

    [Fact]
    public async Task LoadConnectionsAsync_WithPasswordThatCannotBeDecrypted_ReturnsConnectionWithEmptyPassword()
    {
        // Arrange: a DPAPI blob from another Windows user or computer looks like random base64 here
        await InsertStoredConnectionAsync(Convert.ToBase64String(new byte[64]));

        // Act
        var loaded = await _service.LoadConnectionsAsync(CancellationToken);

        // Assert: the old code returned the base64 text itself as the password
        var connection = Assert.Single(loaded);
        Assert.Equal("ftp://192.168.1.10", connection.Address);
        Assert.Empty(connection.Password);
    }

    [Fact]
    public async Task SaveConnectionsAsync_ReplacesPreviouslySavedConnections()
    {
        // Arrange
        await _service.SaveConnectionsAsync(
            [
                CreateConnection("Old 1", "ftp://old-1", "user", "secret"),
                CreateConnection("Old 2", "ftp://old-2", "user", "secret"),
            ],
            CancellationToken);

        // Act
        await _service.SaveConnectionsAsync([CreateConnection("New", "ftp://new", "user", "secret")], CancellationToken);

        // Assert
        var loaded = await _service.LoadConnectionsAsync(CancellationToken);
        Assert.Equal("ftp://new", Assert.Single(loaded).Address);
    }

    [Fact]
    public async Task DeleteConnectionAsync_RemovesConnectionWithThatAddress()
    {
        // Arrange
        await _service.SaveConnectionsAsync(
            [
                CreateConnection("Keep", "ftp://keep", "user", "secret"),
                CreateConnection("Remove", "ftp://remove", "user", "secret"),
            ],
            CancellationToken);

        // Act
        await _service.DeleteConnectionAsync(CreateConnection("Remove", "ftp://remove", "user", "secret"), CancellationToken);

        // Assert
        var loaded = await _service.LoadConnectionsAsync(CancellationToken);
        Assert.Equal("ftp://keep", Assert.Single(loaded).Address);
    }

    [Fact]
    public async Task LoadLanguageSettingAsync_WithoutSettingsFile_ReturnsDefaultLanguage()
    {
        // Act
        var language = await _service.LoadLanguageSettingAsync(CancellationToken);

        // Assert
        Assert.Equal(AppConstants.DefaultLanguage, language);
    }

    [Fact]
    public async Task LoadLanguageSettingAsync_AfterSave_ReturnsSavedLanguage()
    {
        // Arrange
        await _service.SaveLanguageSettingAsync("ru-RU", CancellationToken);

        // Act
        var language = await _service.LoadLanguageSettingAsync(CancellationToken);

        // Assert
        Assert.Equal("ru-RU", language);
    }

    [Fact]
    public async Task LoadBackgroundSettingAsync_WithoutSettingsFile_ReturnsDefaultBackground()
    {
        // Act
        var background = await _service.LoadBackgroundSettingAsync(CancellationToken);

        // Assert
        Assert.Equal(AppConstants.DefaultBackground, background);
    }

    [Fact]
    public async Task LoadBackgroundSettingAsync_AfterSave_ReturnsSavedAvaresPath()
    {
        // Arrange
        const string background = $"{AppConstants.AvaresPrefix}/Assets/Image (1).jpg";
        await _service.SaveBackgroundSettingAsync(background, CancellationToken);

        // Act
        var loaded = await _service.LoadBackgroundSettingAsync(CancellationToken);

        // Assert
        Assert.Equal(background, loaded);
    }

    [Fact]
    public async Task SaveBackgroundSettingAsync_KeepsLanguageInTheSameSettingsFile()
    {
        // Arrange
        await _service.SaveLanguageSettingAsync("ru-RU", CancellationToken);

        // Act
        await _service.SaveBackgroundSettingAsync($"{AppConstants.AvaresPrefix}/Assets/Image (2).jpg", CancellationToken);

        // Assert
        Assert.Equal("ru-RU", await _service.LoadLanguageSettingAsync(CancellationToken));
    }

    private async Task InsertStoredConnectionAsync(string storedPassword)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        context.FtpConnections.Add(CreateConnection("Home NAS", "ftp://192.168.1.10", "admin", storedPassword));
        await context.SaveChangesAsync(CancellationToken);
    }

    private async Task<string> ReadStoredPasswordAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        var stored = await context.FtpConnections.AsNoTracking().SingleAsync(CancellationToken);
        return stored.Password;
    }

    private static FtpConnectionEntity CreateConnection(string name, string address, string username, string password) =>
        new()
        {
            Name = name,
            Address = address,
            Username = username,
            Password = password,
            LastUsed = LastUsed,
        };
}
