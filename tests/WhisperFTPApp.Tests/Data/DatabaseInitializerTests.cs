using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using WhisperFTPApp.Data;

namespace WhisperFTPApp.Tests.Data;

public sealed class DatabaseInitializerTests : IDisposable
{
    // The schema that versions up to 1.4 created with EnsureCreated(), copied from a real user database.
    private const string LegacySchemaSql = """
        CREATE TABLE "FtpConnections" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_FtpConnections" PRIMARY KEY AUTOINCREMENT,
            "Name" TEXT NOT NULL,
            "Address" TEXT NOT NULL,
            "Username" TEXT NOT NULL,
            "Password" TEXT NOT NULL,
            "LastUsed" TEXT NOT NULL
        );
        CREATE INDEX "IX_FtpConnections_Address" ON "FtpConnections" ("Address");
        """;

    private readonly TempDirectory _directory = new();
    private readonly PooledDbContextFactory<AppDbContext> _contextFactory;
    private readonly DatabaseInitializer _initializer;

    public DatabaseInitializerTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_directory.Path, "app.db")}")
            .Options;
        _contextFactory = new PooledDbContextFactory<AppDbContext>(options);
        _initializer = new DatabaseInitializer(_contextFactory);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task InitializeAsync_OnNewDatabase_AppliesAllMigrations()
    {
        // Act
        await _initializer.InitializeAsync(CancellationToken);

        // Assert
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        var applied = await context.Database.GetAppliedMigrationsAsync(CancellationToken);
        Assert.Equal(context.Database.GetMigrations(), applied);
    }

    [Fact]
    public async Task InitializeAsync_OnLegacyDatabaseWithoutHistory_RecordsBaselineAndKeepsData()
    {
        // Arrange: a database as created by EnsureCreated(), with one saved connection
        await using (var legacy = await _contextFactory.CreateDbContextAsync(CancellationToken))
        {
            await legacy.Database.ExecuteSqlRawAsync(LegacySchemaSql, CancellationToken);
            await legacy.Database.ExecuteSqlAsync(
                $"""INSERT INTO "FtpConnections" ("Name", "Address", "Username", "Password", "LastUsed") VALUES ('Home NAS', 'ftp://192.168.1.10', 'admin', 'encrypted', '2026-01-15 10:30:00')""",
                CancellationToken);
        }

        // Act
        await _initializer.InitializeAsync(CancellationToken);

        // Assert
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        var applied = await context.Database.GetAppliedMigrationsAsync(CancellationToken);
        Assert.Contains(DatabaseInitializer.BaselineMigrationId, applied);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(CancellationToken));
        var connection = await context.FtpConnections.AsNoTracking().SingleAsync(CancellationToken);
        Assert.Equal("ftp://192.168.1.10", connection.Address);
    }

    [Fact]
    public async Task InitializeAsync_OnConnectionSavedBeforeConnectionOptions_FillsTheOldDefaults()
    {
        // Arrange: a connection saved before the AddConnectionOptions migration
        await using (var legacy = await _contextFactory.CreateDbContextAsync(CancellationToken))
        {
            await legacy.Database.ExecuteSqlRawAsync(LegacySchemaSql, CancellationToken);
            await legacy.Database.ExecuteSqlAsync(
                $"""INSERT INTO "FtpConnections" ("Name", "Address", "Username", "Password", "LastUsed") VALUES ('Home NAS', 'ftp://192.168.1.10', 'admin', 'encrypted', '2026-01-15 10:30:00')""",
                CancellationToken);
        }

        // Act
        await _initializer.InitializeAsync(CancellationToken);

        // Assert: it reconnects the way every connection used to: port 21, SSL, passive, certificates checked
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        var connection = await context.FtpConnections.AsNoTracking().SingleAsync(CancellationToken);
        Assert.Equal(21, connection.Port);
        Assert.True(connection.EnableSsl);
        Assert.True(connection.UsePassive);
        Assert.False(connection.AllowInvalidCertificates);
    }

    [Fact]
    public async Task InitializeAsync_WhenRunTwice_LeavesDatabaseMigratedAndUsable()
    {
        // Arrange
        await _initializer.InitializeAsync(CancellationToken);

        // Act
        await _initializer.InitializeAsync(CancellationToken);

        // Assert
        await using var context = await _contextFactory.CreateDbContextAsync(CancellationToken);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(CancellationToken));
        context.FtpConnections.Add(new()
        {
            Name = "Work",
            Address = "ftp.example.com",
            Username = "user",
            Password = "encrypted",
        });
        await context.SaveChangesAsync(CancellationToken);
        Assert.Equal(1, await context.FtpConnections.CountAsync(CancellationToken));
    }
}
