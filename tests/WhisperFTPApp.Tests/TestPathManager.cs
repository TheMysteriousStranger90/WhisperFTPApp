using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Tests;

/// <summary>Points the app's data files at a test directory instead of the user's Documents folder.</summary>
internal sealed class TestPathManager(string directory) : IPathManager
{
    public string AppDataDirectory { get; } = directory;

    public string ShellAppDataDirectory => AppDataDirectory;

    public string GetDatabasePath() => Path.Combine(AppDataDirectory, "test.db");

    public string GetLogFilePath() => Path.Combine(AppDataDirectory, "test.log");

    public string GetSettingsFilePath() => Path.Combine(AppDataDirectory, "settings.json");
}
