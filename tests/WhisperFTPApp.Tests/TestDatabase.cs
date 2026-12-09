using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using WhisperFTPApp.Data;

namespace WhisperFTPApp.Tests;

/// <summary>A real SQLite database file in a temporary directory, created with the app's own migrations.</summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly TempDirectory _directory = new();

    private TestDatabase()
    {
        PathManager = new TestPathManager(_directory.Path);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={PathManager.GetDatabasePath()}")
            .Options;
        ContextFactory = new PooledDbContextFactory<AppDbContext>(options);
    }

    public TestPathManager PathManager { get; }

    public PooledDbContextFactory<AppDbContext> ContextFactory { get; }

    public static async Task<TestDatabase> CreateAsync(CancellationToken cancellationToken)
    {
        var database = new TestDatabase();
        try
        {
            await using var context = await database.ContextFactory.CreateDbContextAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
            return database;
        }
        catch
        {
            database.Dispose();
            throw;
        }
    }

    public void Dispose() => _directory.Dispose();
}
