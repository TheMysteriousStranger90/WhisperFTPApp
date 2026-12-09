using System.Runtime.InteropServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhisperFTPApp.Data;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;
using WhisperFTPApp.ViewModels;
using WhisperFTPApp.Views;

namespace WhisperFTPApp.Extensions;

internal static class ServiceCollectionExtensions
{
    public static void AddCommonServices(this IServiceCollection collection)
    {
        collection.AddSingleton<IPathManager, PathManagerService>();

        collection.AddDbContextFactory<AppDbContext>((serviceProvider, options) =>
        {
            var pathManager = serviceProvider.GetRequiredService<IPathManager>();
            var dbPath = pathManager.GetDatabasePath();

            options.UseSqlite($"Data Source={dbPath}",
                sqliteOptions =>
                {
                    sqliteOptions.CommandTimeout(30);
                    sqliteOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                });
#if DEBUG
            options.EnableSensitiveDataLogging();
            options.EnableDetailedErrors();
#endif
        });

        collection.AddSingleton(TimeProvider.System);
        collection.AddSingleton(serviceProvider => new LegacyDataMigrator(
            PathManagerService.LegacyDocumentsDirectory, serviceProvider.GetRequiredService<IPathManager>()));
        collection.AddSingleton<DatabaseInitializer>();
        collection.AddSingleton<AppStartup>();
        collection.AddSingleton<ICertificateTrustStore, CertificateTrustStore>();

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            collection.AddSingleton<ICredentialEncryption, CredentialEncryptionService>();
        }

        collection.AddSingleton<ISettingsService, SettingsService>();
        collection.AddSingleton<IFtpService, FtpService>();
        collection.AddSingleton<IBackgroundService, BackgroundService>();
        collection.AddSingleton<IWifiScannerService, WifiScannerService>();
        collection.AddSingleton<IStatusService, StatusService>();
        // Still a static singleton (LocalizationService.Instance); registered so view models receive it.
        collection.AddSingleton(LocalizationService.Instance);
    }

    public static void AddCommonViewModels(this IServiceCollection collection)
    {
        collection.AddTransient<MainWindowViewModel>();
        collection.AddTransient<FileManagerViewModel>();
        collection.AddTransient<ConnectionViewModel>();
        collection.AddTransient<LocalFileViewModel>();
        collection.AddTransient<SettingsWindowViewModel>();
        collection.AddTransient<ScanWindowViewModel>();
    }

    // Page views are created by ViewLocator from the current page view model, not by the container.
    public static void AddCommonWindows(this IServiceCollection collection) =>
        collection.AddTransient<MainWindow>();
}
