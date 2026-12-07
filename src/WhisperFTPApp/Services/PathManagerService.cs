using System.Globalization;
using WhisperFTPApp.Services.Interfaces;
using WhisperFTPApp.Utils;

namespace WhisperFTPApp.Services;

/// <summary>
/// Locations of the app's data: %LOCALAPPDATA%\AzioWhisperFTP. Versions up to 1.4 used
/// Documents\AzioWhisperFTP, which OneDrive often syncs; SQLite and DPAPI-protected passwords do not survive that.
/// </summary>
internal sealed class PathManagerService : IPathManager
{
    public const string FolderName = "AzioWhisperFTP";
    public const string DataFolderName = "Data";
    public const string LogsFolderName = "Logs";
    public const string DatabaseFileName = "DatabaseAzioWhisperFTP.db";
    public const string SettingsFileName = "settings.json";

    private readonly Lazy<string> _appDataDirectory = new(() =>
    {
        var appDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            FolderName);
        Directory.CreateDirectory(appDataPath);
        return appDataPath;
    });

    /// <summary>Where versions up to 1.4 kept their data.</summary>
    public static string LegacyDocumentsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FolderName);

    public string AppDataDirectory => _appDataDirectory.Value;

    /// <summary>
    /// The data folder as Explorer sees it. In the MSIX package Windows redirects the app's writes to
    /// %LOCALAPPDATA% into the package's private LocalCache; the app itself does not notice, but Explorer
    /// (another process) would open the empty unredirected folder.
    /// </summary>
    public string ShellAppDataDirectory =>
        PackageIdentity.TryGetFamilyName(out var familyName)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Packages", familyName, "LocalCache", "Local", FolderName)
            : AppDataDirectory;

    public string GetDatabasePath()
    {
        var dataDirectory = Path.Combine(AppDataDirectory, DataFolderName);
        Directory.CreateDirectory(dataDirectory);
        return Path.Combine(dataDirectory, DatabaseFileName);
    }

    public string GetLogFilePath()
    {
        var logsDirectory = Path.Combine(AppDataDirectory, LogsFolderName);
        Directory.CreateDirectory(logsDirectory);
        var timestamp = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        return Path.Combine(logsDirectory, $"aziowhisperFTP_{timestamp}.log");
    }

    public string GetSettingsFilePath()
    {
        var dataDirectory = Path.Combine(AppDataDirectory, DataFolderName);
        Directory.CreateDirectory(dataDirectory);
        return Path.Combine(dataDirectory, SettingsFileName);
    }
}
