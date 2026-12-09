namespace WhisperFTPApp.Services.Interfaces;

public interface IPathManager
{
    string AppDataDirectory { get; }

    /// <summary>The data folder as Explorer sees it (differs from <see cref="AppDataDirectory"/> in the MSIX package).</summary>
    string ShellAppDataDirectory { get; }

    string GetDatabasePath();
    string GetLogDirectory();
    string GetSettingsFilePath();
}
