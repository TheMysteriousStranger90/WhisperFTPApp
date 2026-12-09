using WhisperFTPApp.Constants;
using WhisperFTPApp.Data;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp;

/// <summary>Everything that has to happen, in this order, before the main window is shown.</summary>
internal sealed class AppStartup(
    LegacyDataMigrator legacyDataMigrator,
    DatabaseInitializer databaseInitializer,
    ISettingsService settingsService,
    IBackgroundService backgroundService)
{
    /// <summary>Prepares data and settings and returns the culture name of the UI language to apply.</summary>
    public async Task<string> RunAsync(CancellationToken cancellationToken = default)
    {
        // Versions up to 1.4 kept their data in Documents; bring it over before the database is opened.
        CopyLegacyData();

        // Applies EF Core migrations (and baselines databases created by EnsureCreated in older versions).
        await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
        StaticFileLogger.LogInformation("Database initialized successfully");

        // The only place the background is loaded; the main window reads the result.
        await backgroundService.InitializeAsync(cancellationToken).ConfigureAwait(false);

        var language = await settingsService.LoadLanguageSettingAsync(cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(language) ? AppConstants.DefaultLanguage : language;
    }

    private void CopyLegacyData()
    {
        try
        {
            legacyDataMigrator.CopyLegacyDataIfNeeded();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Start with a fresh data folder; the old files stay untouched in Documents.
            StaticFileLogger.LogException(ex, "Could not copy data from the old Documents folder");
        }
    }
}
