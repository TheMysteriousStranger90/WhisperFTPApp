using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using WhisperFTPApp.Data;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;
using WhisperFTPApp.Views;

namespace WhisperFTPApp;

internal sealed partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        if (!Design.IsDesignMode)
        {
            try
            {
                StaticFileLogger.LogInformation("Application initializing...");
                LocalizationService.Instance.SetLanguage("en");
                StaticFileLogger.LogInformation("Default language set successfully");
            }
            catch (Exception ex)
            {
                StaticFileLogger.LogException(ex, "Error setting language");
            }
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        try
        {
            DisableAvaloniaDataAnnotationValidation();

            var collection = new ServiceCollection();

            collection.AddCommonServices();
            collection.AddCommonViewModels();
            collection.AddCommonWindows();

            _serviceProvider = collection.BuildServiceProvider();

            if (!Design.IsDesignMode)
            {
                InitializeDatabase();
                LoadSavedLanguage();
                _ = InitializeServicesAsync();
            }

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = _serviceProvider.GetRequiredService<MainWindow>();
                desktop.Exit += OnExit;

                StaticFileLogger.LogInformation("Application initialized successfully");
            }

            base.OnFrameworkInitializationCompleted();
        }
        catch (Exception ex)
        {
            if (!Design.IsDesignMode)
            {
                StaticFileLogger.LogException(ex, "Application startup failed");
            }

            throw;
        }
    }

    // Avoid duplicate validation from both Avalonia and the view models:
    // remove only the DataAnnotations plugin instead of whatever happens to sit at index 0.
    private static void DisableAvaloniaDataAnnotationValidation()
    {
        var pluginsToRemove = BindingPlugins.DataValidators
            .OfType<DataAnnotationsValidationPlugin>()
            .ToArray();

        foreach (var plugin in pluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }

    // Versions up to 1.4 kept their data in Documents; bring it over before the database is opened.
    private void CopyLegacyData()
    {
        if (_serviceProvider == null) return;

        try
        {
            _serviceProvider.GetRequiredService<LegacyDataMigrator>().CopyLegacyDataIfNeeded();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Start with a fresh data folder; the old files stay untouched in Documents.
            StaticFileLogger.LogException(ex, "Could not copy data from the old Documents folder");
        }
    }

    private void InitializeDatabase()
    {
        if (_serviceProvider == null) return;

        CopyLegacyData();

        try
        {
            var pathManager = _serviceProvider.GetRequiredService<IPathManager>();
            var dbPath = pathManager.GetDatabasePath();
            StaticFileLogger.LogInformation($"Initializing database at: {dbPath}");

            // Applies EF Core migrations (and baselines databases created by EnsureCreated in older versions).
            _serviceProvider.GetRequiredService<DatabaseInitializer>().Initialize();

            StaticFileLogger.LogInformation("Database initialized successfully");
        }
        catch (Exception dbEx)
        {
            StaticFileLogger.LogException(dbEx, "Database initialization failed");
            throw;
        }
    }

    private void LoadSavedLanguage()
    {
        if (_serviceProvider == null) return;

        try
        {
            var settingsService = _serviceProvider.GetRequiredService<ISettingsService>();
            var language = settingsService.LoadLanguageSettingAsync().GetAwaiter().GetResult();

            if (!string.IsNullOrWhiteSpace(language))
            {
                LocalizationService.Instance.SetLanguage(language);
                StaticFileLogger.LogInformation($"Saved language restored: {language}");
            }
        }
        catch (Exception ex)
        {
            StaticFileLogger.LogException(ex, "Error loading saved language");
        }
    }

    private async Task InitializeServicesAsync()
    {
        if (_serviceProvider == null) return;

        try
        {
            var backgroundService = _serviceProvider.GetRequiredService<IBackgroundService>();
            await backgroundService.InitializeAsync().ConfigureAwait(false);
            StaticFileLogger.LogInformation("Background service initialized");
        }
        catch (Exception ex)
        {
            StaticFileLogger.LogException(ex, "Service initialization failed");
        }
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        try
        {
            StaticFileLogger.LogInformation("Application shutting down...");
            StaticFileLogger.Flush();

            _serviceProvider?.Dispose();

            StaticFileLogger.LogInformation("Application closed successfully");
            StaticFileLogger.Flush();
        }
        catch (Exception ex)
        {
            StaticFileLogger.LogException(ex, "Error during shutdown");
        }
    }
}
