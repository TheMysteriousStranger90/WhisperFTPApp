using Microsoft.Data.Sqlite;

namespace WhisperFTPApp.Tests;

/// <summary>A unique directory under %TEMP% that is deleted when the test finishes.</summary>
internal sealed class TempDirectory : IDisposable
{
    private const int MaxDeleteAttempts = 6;

    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WhisperFTPApp.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        // Pooled SQLite connections keep database files open; release them before deleting.
        SqliteConnection.ClearAllPools();

        // An antivirus or indexer may still hold a fresh database file for a moment
        // ("TEST.DB-SHM.tmp is being used by another process"): retry briefly, then let the error show.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < MaxDeleteAttempts)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(100 * attempt));
            }
        }
    }
}
