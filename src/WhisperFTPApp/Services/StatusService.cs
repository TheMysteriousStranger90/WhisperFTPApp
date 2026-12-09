using System.Reactive.Subjects;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Services;

internal sealed class StatusService : IStatusService, IDisposable
{
    private readonly Subject<string> _messages = new();

    // Reports may come from several threads: Subject.OnNext must not run concurrently or after Dispose.
    private readonly Lock _gate = new();
    private bool _disposed;

    public IObservable<string> Messages => _messages;

    public void Report(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        lock (_gate)
        {
            // An operation still finishing while the app shuts down has nobody left to tell.
            if (!_disposed)
            {
                _messages.OnNext(message);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _messages.OnCompleted();
            _messages.Dispose();
        }
    }
}
