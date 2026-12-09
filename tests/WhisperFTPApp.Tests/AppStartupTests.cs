using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Data;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests;

public sealed class AppStartupTests : IDisposable
{
    private readonly TempDirectory _legacy = new();
    private readonly TempDirectory _current = new();
    private readonly TestPathManager _pathManager;
    private readonly PooledDbContextFactory<AppDbContext> _contextFactory;
    private readonly SettingsService _settingsService;
    private readonly BackgroundService _backgroundService;
    private readonly AppStartup _startup;

    public AppStartupTests()
    {
        _pathManager = new TestPathManager(_current.Path);
        _contextFactory = new PooledDbContextFactory<AppDbContext>(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={_pathManager.GetDatabasePath()}")
            .Options);
        _settingsService = new SettingsService(_contextFactory, new CredentialEncryptionService(), _pathManager);
        _backgroundService = new BackgroundService(_settingsService);
        _startup = new AppStartup(
            new LegacyDataMigrator(_legacy.Path, _pathManager),
            new DatabaseInitializer(_contextFactory),
            _settingsService,
            _backgroundService);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _backgroundService.Dispose();
        _settingsService.Dispose();
        _legacy.Dispose();
        _current.Dispose();
    }

    [Fact]
    public async Task RunAsync_OnFirstStart_CreatesTheDatabaseAndReturnsTheDefaultLanguage()
    {
        // Act
        var language = await _startup.RunAsync(CancellationToken);

        // Assert
        Assert.Equal(AppConstants.DefaultLanguage, language);
        Assert.Equal(AppConstants.DefaultBackground, _backgroundService.CurrentBackground);
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(CancellationToken));
    }

    [Fact]
    public async Task RunAsync_AfterUpgradeFromDocumentsFolder_RestoresSavedLanguageAndBackground()
    {
        // Arrange: settings written by version 1.4 in Documents\AzioWhisperFTP\Data
        var legacyData = Directory.CreateDirectory(Path.Combine(_legacy.Path, PathManagerService.DataFolderName));
        await File.WriteAllTextAsync(
            Path.Combine(legacyData.FullName, PathManagerService.SettingsFileName),
            """{"BackgroundPathImage":"/Assets/Image (1).jpg","Language":"ru-RU"}""",
            CancellationToken);

        // Act
        var language = await _startup.RunAsync(CancellationToken);

        // Assert
        Assert.Equal("ru-RU", language);
        Assert.Equal($"{AppConstants.AvaresPrefix}/Assets/Image (1).jpg", _backgroundService.CurrentBackground);
    }

    [Fact]
    public async Task RunAsync_WhenRunTwice_KeepsTheDatabaseUsable()
    {
        // Arrange
        await _startup.RunAsync(CancellationToken);

        // Act
        var language = await _startup.RunAsync(CancellationToken);

        // Assert
        Assert.Equal(AppConstants.DefaultLanguage, language);
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(CancellationToken));
    }
}
