using WhisperFTPApp.Logger;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Data;

/// <summary>
/// One-time copy of the database and settings from Documents\AzioWhisperFTP (versions up to 1.4) into
/// the current data folder. Must run before the database is opened. The old files are left in place.
/// </summary>
internal sealed class LegacyDataMigrator(string legacyDirectory, IPathManager pathManager)
{
    // SQLite may keep part of the database in these files next to the .db file.
    private static readonly string[] DatabaseCompanionSuffixes = ["-wal", "-shm"];

    /// <summary>Copies what is missing in the current data folder. Returns <see langword="true"/> if anything was copied.</summary>
    public bool CopyLegacyDataIfNeeded()
    {
        var legacyDataDirectory = Path.Combine(legacyDirectory, PathManagerService.DataFolderName);
        if (!Directory.Exists(legacyDataDirectory))
        {
            return false;
        }

        var copied = false;

        var legacyDatabase = Path.Combine(legacyDataDirectory, PathManagerService.DatabaseFileName);
        var targetDatabase = pathManager.GetDatabasePath();
        if (File.Exists(legacyDatabase) && !File.Exists(targetDatabase))
        {
            // Companions first: SQLite must never see the .db without its -wal file.
            foreach (var suffix in DatabaseCompanionSuffixes)
            {
                CopyIfExists(legacyDatabase + suffix, targetDatabase + suffix);
            }

            CopyIfExists(legacyDatabase, targetDatabase);
            copied = true;
        }

        var legacySettings = Path.Combine(legacyDataDirectory, PathManagerService.SettingsFileName);
        var targetSettings = pathManager.GetSettingsFilePath();
        if (File.Exists(legacySettings) && !File.Exists(targetSettings))
        {
            CopyIfExists(legacySettings, targetSettings);
            copied = true;
        }

        if (copied)
        {
            StaticFileLogger.LogInformation(
                $"Copied data from {legacyDirectory} to {pathManager.AppDataDirectory}; the old folder was left in place");
        }

        return copied;
    }

    // Copies through a temporary file, so an interrupted copy never leaves a half-written target behind
    // (the next start simply tries again).
    private static void CopyIfExists(string source, string target)
    {
        if (!File.Exists(source))
        {
            return;
        }

        var temporary = target + ".copying";
        File.Copy(source, temporary, overwrite: true);
        File.Move(temporary, target, overwrite: false);
    }
}
