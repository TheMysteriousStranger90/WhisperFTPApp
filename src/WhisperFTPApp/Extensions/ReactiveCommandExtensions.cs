using System.Globalization;
using System.Reactive.Disposables;
using ReactiveUI;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Extensions;

internal static class ReactiveCommandExtensions
{
    /// <summary>
    /// Observes <c>ThrownExceptions</c> of the given commands: the error is logged with its stack trace and a
    /// localized "operation failed" message is shown through <paramref name="showStatus"/>. Without this an
    /// exception escaping a command reaches <c>RxApp.DefaultExceptionHandler</c> and the user sees nothing.
    /// </summary>
    /// <remarks>ReactiveCommand delivers ThrownExceptions on the UI thread, so <paramref name="showStatus"/> may touch bound properties.</remarks>
    public static void ReportErrorsTo(
        this CompositeDisposable subscriptions,
        Action<string> showStatus,
        params IReadOnlyList<(IHandleObservableErrors Command, string Name)> commands)
    {
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(showStatus);
        ArgumentNullException.ThrowIfNull(commands);

        foreach (var (command, name) in commands)
        {
            subscriptions.Add(command.ThrownExceptions.Subscribe(exception =>
            {
                StaticFileLogger.LogException(exception, $"Command {name} failed");
                showStatus(FormatError(exception));
            }));
        }
    }

    internal static string FormatError(Exception exception) =>
        string.Format(
            CultureInfo.CurrentCulture,
            LocalizationService.Instance.GetString("CommandFailed"),
            exception.Message);
}
