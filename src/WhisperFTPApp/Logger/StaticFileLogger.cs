using Microsoft.Extensions.Logging;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Logger;

/// <summary>
/// The app's log, callable from anywhere. Writes through a <see cref="LogFileWriter"/>: by default the daily files
/// in <c>%LOCALAPPDATA%\AzioWhisperFTP\Logs</c>; tests point it at a temporary folder with <see cref="Configure"/>.
/// </summary>
internal static class StaticFileLogger
{
    private static readonly Lazy<PathManagerService> _pathManager = new(() => new PathManagerService());

    private static readonly Lazy<LogFileWriter> _defaultWriter =
        new(() => new LogFileWriter(_pathManager.Value.GetLogDirectory(), TimeProvider.System));

    private static LogFileWriter? _configuredWriter;

    static StaticFileLogger()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Flush();
    }

    public static bool IsEnabled { get; set; } = true;

    // As Explorer sees it, so "Open log folder" also works in the MSIX package.
    public static string LogFolderPath => _pathManager.Value.ShellAppDataDirectory;

    private static LogFileWriter Writer => Volatile.Read(ref _configuredWriter) ?? _defaultWriter.Value;

    /// <summary>Sends every later line to <paramref name="writer"/> (tests: a temporary folder).</summary>
    public static void Configure(LogFileWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Volatile.Write(ref _configuredWriter, writer);
    }

    private static void Log(LogLevel logLevel, string message)
    {
        if (IsEnabled && logLevel != LogLevel.None)
        {
            Writer.Write(logLevel, message);
        }
    }

    public static void LogInformation(string message) => Log(LogLevel.Information, message);
    public static void LogError(string message) => Log(LogLevel.Error, message);
    public static void LogWarning(string message) => Log(LogLevel.Warning, message);
    public static void LogDebug(string message) => Log(LogLevel.Debug, message);
    public static void LogTrace(string message) => Log(LogLevel.Trace, message);

    public static void LogException(Exception ex, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(ex);
        var message = string.IsNullOrEmpty(context)
            ? $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"
            : $"{context} - {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}";
        Log(LogLevel.Error, message);
    }

    /// <summary>Writes everything queued so far (exit, crash handlers).</summary>
    public static void Flush() => Writer.Flush();
}
