using System.Reactive;
using Avalonia;
using ReactiveUI;
using ReactiveUI.Avalonia;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Services;

namespace WhisperFTPApp;

internal static class Program
{
    private static SingleInstanceService? _singleInstance;

    [STAThread]
    public static int Main(string[] args)
    {
        RegisterGlobalExceptionHandlers();

        _singleInstance = new SingleInstanceService();

        if (!_singleInstance.TryAcquire())
        {
            SingleInstanceService.BringExistingInstanceToFront();
            _singleInstance.Dispose();
            return 1;
        }

        try
        {
            return BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            _singleInstance.Dispose();
            StaticFileLogger.Flush();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .UseReactiveUI();

    // Without these, a crash leaves no trace: the log is written in batches once a second.
    private static void RegisterGlobalExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
            {
                StaticFileLogger.LogException(exception, "Unhandled exception, the application is terminating");
            }
            else
            {
                StaticFileLogger.LogError($"Unhandled non-exception object: {e.ExceptionObject}");
            }

            StaticFileLogger.Flush();
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            StaticFileLogger.LogException(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        // ReactiveUI's default handler rethrows on the UI thread and kills the app. Commands handle their
        // expected errors themselves, so anything arriving here is a bug: log it and keep the app running.
        RxApp.DefaultExceptionHandler = Observer.Create<Exception>(exception =>
        {
            StaticFileLogger.LogException(exception, "Unhandled exception in a ReactiveUI command or subscription");
            StaticFileLogger.Flush();
        });
    }
}
