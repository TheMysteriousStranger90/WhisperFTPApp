using System.Reactive;
using Avalonia;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using ReactiveUI.Avalonia.Reactive;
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
            .UseReactiveUI(rxui => rxui.WithExceptionHandler(ReactiveErrorHandler));

    // ReactiveUI's default handler breaks into the debugger and throws, which kills the app. Commands handle their
    // expected errors themselves, so anything arriving here is a bug: log it and keep the app running.
    private static readonly IObserver<Exception> ReactiveErrorHandler = Observer.Create<Exception>(exception =>
    {
        StaticFileLogger.LogException(exception, "Unhandled exception in a ReactiveUI command or subscription");
        StaticFileLogger.Flush();
    });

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
    }
}
