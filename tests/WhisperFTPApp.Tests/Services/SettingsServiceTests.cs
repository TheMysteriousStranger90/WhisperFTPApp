using System.Text.Json;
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
    private readonly TestPathManager _pathManager;
    private IDbContextFactory<AppDbContext> _contextFactory = null!;
    private SettingsService _service = null!;

    public SettingsServiceTests()
    {
        _pathManager = new TestPathManager(_directory.Path);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={_pathManager.GetDatabasePath()}")
            .Options;
        _contextFactory = new PooledDbContextFactory<AppDbContext>(options);

        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        await context.Database.MigrateAsync(CancellationToken);

        _service = new SettingsService(_contextFactory, _encryption, _pathManager);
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

    [Fact]
    public async Task LoadConnectionsAsync_ReturnsTheDatabaseIds()
    {
        // Arrange
        await _service.SaveConnectionsAsync([CreateConnection("Home NAS", "ftp://192.168.1.10", "admin", "secret")],
            CancellationToken);

        // Act
        var loaded = await _service.LoadConnectionsAsync(CancellationToken);

        // Assert: without the Id, deleting or updating cannot target the right row
        Assert.True(Assert.Single(loaded).Id > 0);
    }

    [Fact]
    public async Task SaveConnectionsAsync_ForAnAlreadySavedConnection_UpdatesTheRowInPlace()
    {
        // Arrange
        await _service.SaveConnectionsAsync([CreateConnection("Home NAS", "ftp://192.168.1.10", "admin", "old")],
            CancellationToken);
        var saved = Assert.Single(await _service.LoadConnectionsAsync(CancellationToken));
        saved.Password = "new";
        saved.LastUsed = LastUsed.AddDays(1);

        // Act
        await _service.SaveConnectionsAsync([saved], CancellationToken);

        // Assert: the old code deleted every row and inserted new ones, so Ids changed on every save
        var reloaded = Assert.Single(await _service.LoadConnectionsAsync(CancellationToken));
        Assert.Equal(saved.Id, reloaded.Id);
        Assert.Equal("new", reloaded.Password);
        Assert.Equal(LastUsed.AddDays(1), reloaded.LastUsed);
    }

    [Fact]
    public async Task SaveConnectionsAsync_WithNewUnsavedEntryForSameServerAndUser_UpdatesTheExistingRow()
    {
        // Arrange: the view model builds a fresh entity (Id 0) after every successful connect
        await _service.SaveConnectionsAsync([CreateConnection("Home NAS", "ftp://192.168.1.10", "admin", "old")],
            CancellationToken);
        var originalId = Assert.Single(await _service.LoadConnectionsAsync(CancellationToken)).Id;

        // Act
        await _service.SaveConnectionsAsync([CreateConnection("Home NAS", "FTP://192.168.1.10", "admin", "new")],
            CancellationToken);

        // Assert
        var reloaded = Assert.Single(await _service.LoadConnectionsAsync(CancellationToken));
        Assert.Equal(originalId, reloaded.Id);
        Assert.Equal("new", reloaded.Password);
    }

    [Fact]
    public async Task DeleteConnectionAsync_WithTwoAccountsOnTheSameServer_DeletesOnlyTheSelectedOne()
    {
        // Arrange
        await _service.SaveConnectionsAsync(
            [
                CreateConnection("Admin", "ftp://192.168.1.10", "admin", "secret"),
                CreateConnection("Guest", "ftp://192.168.1.10", "guest", "secret"),
            ],
            CancellationToken);
        var guest = (await _service.LoadConnectionsAsync(CancellationToken)).Single(c => c.Username == "guest");

        // Act
        await _service.DeleteConnectionAsync(guest, CancellationToken);

        // Assert: the old code deleted the first row with that address, which could be the wrong account
        Assert.Equal("admin", Assert.Single(await _service.LoadConnectionsAsync(CancellationToken)).Username);
    }

    [Fact]
    public async Task SaveLanguageAndBackground_AtTheSameTime_KeepsBothValues()
    {
        for (var round = 0; round < 20; round++)
        {
            // Arrange
            var background = $"{AppConstants.AvaresPrefix}/Assets/Image ({(round % 4) + 1}).jpg";
            var language = round % 2 == 0 ? "ru-RU" : "en";

            // Act
            await Task.WhenAll(
                Task.Run(() => _service.SaveLanguageSettingAsync(language, CancellationToken), CancellationToken),
                Task.Run(() => _service.SaveBackgroundSettingAsync(background, CancellationToken), CancellationToken));

            // Assert: with separate locks for reading and writing, one save could overwrite the other
            Assert.Equal(language, await _service.LoadLanguageSettingAsync(CancellationToken));
            Assert.Equal(background, await _service.LoadBackgroundSettingAsync(CancellationToken));
        }
    }

    [Fact]
    public async Task SaveLanguageSettingAsync_WritesValidJsonAndLeavesNoTemporaryFile()
    {
        // Act
        await _service.SaveLanguageSettingAsync("ru-RU", CancellationToken);

        // Assert
        var settingsPath = _pathManager.GetSettingsFilePath();
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(settingsPath, CancellationToken));
        Assert.Equal("ru-RU", json.RootElement.GetProperty("Language").GetString());
        Assert.False(File.Exists(settingsPath + ".tmp"));
    }

    [Fact]
    public async Task LoadLanguageSettingAsync_WithDamagedSettingsFile_ReturnsTheDefaultLanguage()
    {
        // Arrange: e.g. a file truncated by a crash in an older version
        await File.WriteAllTextAsync(_pathManager.GetSettingsFilePath(), """{"Language":"ru-""", CancellationToken);

        // Act
        var language = await _service.LoadLanguageSettingAsync(CancellationToken);

        // Assert
        Assert.Equal(AppConstants.DefaultLanguage, language);
    }

    [Fact]
    public async Task LoadLanguageSettingAsync_WhenCancelled_ThrowsInsteadOfReturningDefaults()
    {
        // Arrange
        await _service.SaveLanguageSettingAsync("ru-RU", CancellationToken);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var exception = await Record.ExceptionAsync(() => _service.LoadLanguageSettingAsync(cancellation.Token));

        // Assert
        Assert.IsType<OperationCanceledException>(exception, exactMatch: false);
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

    [Fact]
    public async Task LoadConnectionsAsync_AfterSave_ReturnsTheConnectionOptions()
    {
        // Arrange
        var connection = CreateConnection("Old NAS", "192.168.1.20", "admin", "secret");
        connection.Port = 2121;
        connection.EnableSsl = false;
        connection.UsePassive = false;
        connection.AllowInvalidCertificates = true;
        await _service.SaveConnectionsAsync([connection], CancellationToken);

        // Act
        var loaded = Assert.Single(await _service.LoadConnectionsAsync(CancellationToken));

        // Assert
        Assert.Equal(2121, loaded.Port);
        Assert.False(loaded.EnableSsl);
        Assert.False(loaded.UsePassive);
        Assert.True(loaded.AllowInvalidCertificates);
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
