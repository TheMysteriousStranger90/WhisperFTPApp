using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using WhisperFTPApp.Data;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Data;

public sealed class LegacyDataMigratorTests : IDisposable
{
    private readonly TempDirectory _legacy = new();
    private readonly TempDirectory _current = new();
    private readonly TestPathManager _pathManager;
    private readonly LegacyDataMigrator _migrator;

    public LegacyDataMigratorTests()
    {
        _pathManager = new TestPathManager(_current.Path);
        _migrator = new LegacyDataMigrator(_legacy.Path, _pathManager);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private string LegacyDataDirectory => Path.Combine(_legacy.Path, PathManagerService.DataFolderName);

    private string LegacyDatabasePath => Path.Combine(LegacyDataDirectory, PathManagerService.DatabaseFileName);

    private string LegacySettingsPath => Path.Combine(LegacyDataDirectory, PathManagerService.SettingsFileName);

    public void Dispose()
    {
        _legacy.Dispose();
        _current.Dispose();
    }

    [Fact]
    public async Task CopyLegacyDataIfNeeded_WithLegacyDatabaseAndSettings_CopiesBothAndKeepsTheOriginals()
    {
        // Arrange
        Directory.CreateDirectory(LegacyDataDirectory);
        await File.WriteAllTextAsync(LegacyDatabasePath, "database bytes", CancellationToken);
        await File.WriteAllTextAsync(LegacySettingsPath, """{"Language":"ru-RU"}""", CancellationToken);

        // Act
        var copied = _migrator.CopyLegacyDataIfNeeded();

        // Assert
        Assert.True(copied);
        Assert.Equal("database bytes", await File.ReadAllTextAsync(_pathManager.GetDatabasePath(), CancellationToken));
        Assert.Equal("""{"Language":"ru-RU"}""",
            await File.ReadAllTextAsync(_pathManager.GetSettingsFilePath(), CancellationToken));
        Assert.True(File.Exists(LegacyDatabasePath));
        Assert.True(File.Exists(LegacySettingsPath));
        Assert.Empty(Directory.GetFiles(_current.Path, "*.copying"));
    }

    [Fact]
    public async Task CopyLegacyDataIfNeeded_WhenCurrentDatabaseExists_DoesNotOverwriteIt()
    {
        // Arrange
        Directory.CreateDirectory(LegacyDataDirectory);
        await File.WriteAllTextAsync(LegacyDatabasePath, "old database", CancellationToken);
        await File.WriteAllTextAsync(_pathManager.GetDatabasePath(), "current database", CancellationToken);

        // Act
        var copied = _migrator.CopyLegacyDataIfNeeded();

        // Assert
        Assert.False(copied);
        Assert.Equal("current database", await File.ReadAllTextAsync(_pathManager.GetDatabasePath(), CancellationToken));
    }

    [Fact]
    public void CopyLegacyDataIfNeeded_WithoutLegacyFolder_CopiesNothing()
    {
        // Act
        var copied = _migrator.CopyLegacyDataIfNeeded();

        // Assert
        Assert.False(copied);
        Assert.False(File.Exists(_pathManager.GetDatabasePath()));
    }

    [Fact]
    public async Task CopyLegacyDataIfNeeded_WithWriteAheadLog_CopiesItNextToTheDatabase()
    {
        // Arrange
        Directory.CreateDirectory(LegacyDataDirectory);
        await File.WriteAllTextAsync(LegacyDatabasePath, "database", CancellationToken);
        await File.WriteAllTextAsync(LegacyDatabasePath + "-wal", "pending pages", CancellationToken);

        // Act
        _migrator.CopyLegacyDataIfNeeded();

        // Assert
        Assert.Equal("pending pages",
            await File.ReadAllTextAsync(_pathManager.GetDatabasePath() + "-wal", CancellationToken));
    }

    [Fact]
    public async Task CopyLegacyDataIfNeeded_CopiedDatabase_KeepsSavedConnections()
    {
        // Arrange: a real database in the old location, created by the app's migrations
        Directory.CreateDirectory(LegacyDataDirectory);
        await using (var legacy = new AppDbContext(CreateOptions(LegacyDatabasePath)))
        {
            await legacy.Database.MigrateAsync(CancellationToken);
            legacy.FtpConnections.Add(new()
            {
                Name = "Home NAS",
                Address = "ftp://192.168.1.10",
                Username = "admin",
                Password = "encrypted",
            });
            await legacy.SaveChangesAsync(CancellationToken);
        }

        // Act
        _migrator.CopyLegacyDataIfNeeded();
        await new DatabaseInitializer(new PooledDbContextFactory<AppDbContext>(CreateOptions(_pathManager.GetDatabasePath())))
            .InitializeAsync(CancellationToken);

        // Assert
        await using var current = new AppDbContext(CreateOptions(_pathManager.GetDatabasePath()));
        var connection = await current.FtpConnections.AsNoTracking().SingleAsync(CancellationToken);
        Assert.Equal("ftp://192.168.1.10", connection.Address);
    }

    private static DbContextOptions<AppDbContext> CreateOptions(string databasePath) =>
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={databasePath}").Options;
}
