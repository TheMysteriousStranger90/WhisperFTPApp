using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace WhisperFTPApp.Logger;

/// <summary>
/// Writes log lines to daily files in one folder: <c>aziowhisperFTP_20261209.log</c>, then
/// <c>aziowhisperFTP_20261209_1.log</c>... once a file reaches its size limit. Lines are queued and written in
/// batches once a second (or on <see cref="Flush"/>), each into the file of the day it was logged on.
/// Only the newest log files are kept.
/// </summary>
internal sealed class LogFileWriter : IDisposable
{
    public const string FilePrefix = "aziowhisperFTP_";
    public const long DefaultMaxFileBytes = 10 * 1024 * 1024;
    public const int DefaultMaxFiles = 30;

    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(1);

    private readonly string _directory;
    private readonly TimeProvider _timeProvider;
    private readonly long _maxFileBytes;
    private readonly int _maxFiles;
    private readonly ConcurrentQueue<(DateOnly Day, string Line)> _queue = new();
    private readonly Lock _writeLock = new();
    private readonly ITimer _timer;
    private DateOnly? _cleanedUpOn;
    private volatile bool _disposed;

    public LogFileWriter(string directory, TimeProvider timeProvider, long maxFileBytes = DefaultMaxFileBytes,
        int maxFiles = DefaultMaxFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFileBytes, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFiles, 1);

        _directory = directory;
        _timeProvider = timeProvider;
        _maxFileBytes = maxFileBytes;
        _maxFiles = maxFiles;
        _timer = timeProvider.CreateTimer(_ => WriteQueued(TimeSpan.Zero), null, FlushInterval, FlushInterval);
    }

    public string Directory => _directory;

    public void Write(LogLevel level, string message)
    {
        if (_disposed)
        {
            return;
        }

        var now = _timeProvider.GetLocalNow();
        var line = string.Create(CultureInfo.InvariantCulture,
            $"{now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level,-11}] {message}");
        _queue.Enqueue((DateOnly.FromDateTime(now.DateTime), line));
    }

    /// <summary>
    /// Writes everything queued so far. Waits up to two seconds for a write already running, so the last lines
    /// reach the file on exit or in a crash handler.
    /// </summary>
    public void Flush() => WriteQueued(TimeSpan.FromSeconds(2));

    // The timer passes zero: if a write is running it skips this round instead of piling up threads.
    private void WriteQueued(TimeSpan lockTimeout)
    {
        // After Dispose (e.g. ProcessExit flushing a writer tests already disposed) there is nothing to do.
        if (_disposed || _queue.IsEmpty || !_writeLock.TryEnter(lockTimeout))
        {
            return;
        }

        try
        {
            var lines = new List<(DateOnly Day, string Line)>();
            while (_queue.TryDequeue(out var entry))
            {
                lines.Add(entry);
            }

            System.IO.Directory.CreateDirectory(_directory);

            // An entry logged at 23:59:59 and written at 00:00:01 still belongs to the day before.
            foreach (var day in lines.GroupBy(entry => entry.Day))
            {
                AppendToDayFile(day.Key, [.. day.Select(entry => entry.Line)]);
                if (_cleanedUpOn != day.Key)
                {
                    DeleteOldFiles();
                    _cleanedUpOn = day.Key;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nowhere to report a failing log; the lines of this batch are lost, the next batch tries again.
            System.Diagnostics.Debug.WriteLine($"Logger error: {ex.Message}");
        }
        finally
        {
            _writeLock.Exit();
        }
    }

    private void AppendToDayFile(DateOnly day, List<string> lines)
    {
        var stem = FilePrefix + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var pending = lines;
        var part = -1;
        while (pending.Count > 0)
        {
            part++;
            var path = Path.Combine(_directory, part == 0 ? $"{stem}.log" : $"{stem}_{part}.log");
            var size = File.Exists(path) ? new FileInfo(path).Length : 0;
            if (size >= _maxFileBytes)
            {
                continue;
            }

            // Fill this part up to the limit (always at least one line, so a huge line cannot loop forever).
            var take = 0;
            for (; take < pending.Count; take++)
            {
                size += Encoding.UTF8.GetByteCount(pending[take]) + Environment.NewLine.Length;
                if (size > _maxFileBytes && take > 0)
                {
                    break;
                }
            }

            File.AppendAllLines(path, pending.Take(take));
            pending = pending[take..];
        }
    }

    // Keeps the newest files; called once per day written to.
    private void DeleteOldFiles()
    {
        var old = new DirectoryInfo(_directory).GetFiles($"{FilePrefix}*.log")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenByDescending(file => file.Name, StringComparer.Ordinal)
            .Skip(_maxFiles);

        foreach (var file in old)
        {
            try
            {
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Open in an editor, say: it is deleted on a later day.
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _timer.Dispose();
        Flush();
        _disposed = true;
    }
}
