using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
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
    }

    public override void OnFrameworkInitializationCompleted()
    {
        DisableAvaloniaDataAnnotationValidation();

        var collection = new ServiceCollection();
        collection.AddCommonServices();
        collection.AddCommonViewModels();
        collection.AddCommonWindows();
        _serviceProvider = collection.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += OnExit;

            if (Design.IsDesignMode)
            {
                desktop.MainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            }
            else
            {
                // The main window is created once the data, language and background are ready.
                desktop.Startup += OnStartup;
            }
        }

        base.OnFrameworkInitializationCompleted();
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

    // async void is acceptable here: this is an event handler and it handles every exception itself.
    private async void OnStartup(object? sender, ControlledApplicationLifetimeStartupEventArgs e)
    {
        if (_serviceProvider is null || ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        try
        {
            StaticFileLogger.LogInformation("Application initializing...");

            var language = await _serviceProvider.GetRequiredService<AppStartup>().RunAsync();

            // Back on the UI thread: language resources and windows must be touched only here.
            _serviceProvider.GetRequiredService<ILocalizer>().SetLanguage(language);
            StaticFileLogger.LogInformation($"Language applied: {language}");

            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            desktop.MainWindow = mainWindow;
            mainWindow.Show();

            StaticFileLogger.LogInformation("Application initialized successfully");
        }
        catch (Exception ex)
        {
            StaticFileLogger.LogException(ex, "Application startup failed");
            StaticFileLogger.Flush();
            desktop.Shutdown(1);
        }
    }

    // Exit is a synchronous event; every singleton implements IDisposable (FtpService closes its
    // connection there), so the synchronous Dispose is enough and avoids blocking on async disposal.
    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        try
        {
            StaticFileLogger.LogInformation("Application shutting down...");

            _serviceProvider?.Dispose();

            StaticFileLogger.LogInformation("Application closed successfully");
        }
        catch (Exception ex)
        {
            StaticFileLogger.LogException(ex, "Error during shutdown");
        }
        finally
        {
            StaticFileLogger.Flush();
        }
    }
}
