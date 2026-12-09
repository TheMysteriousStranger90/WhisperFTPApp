namespace WhisperFTPApp.Helpers;

/// <summary>
/// Lets only the latest run of an operation (such as refreshing a file list) finish: starting a run cancels
/// the one before it, and <see cref="End"/> tells a run whether it was still the latest.
/// </summary>
/// <example>
/// <code>
/// var run = await _refreshes.BeginAsync(cancellationToken);
/// try { ...; run.Token.ThrowIfCancellationRequested(); /* show the result */ }
/// catch (OperationCanceledException) when (run.IsCancellationRequested) { /* superseded */ }
/// finally { if (_refreshes.End(run)) { /* clear the busy flag */ } }
/// </code>
/// </example>
internal sealed class LatestOperation : IDisposable
{
    private CancellationTokenSource? _current;

    /// <summary>Starts a run, linked to <paramref name="cancellationToken"/>, and cancels the previous one.</summary>
    public async Task<CancellationTokenSource> BeginAsync(CancellationToken cancellationToken)
    {
        var previous = _current;
        var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _current = run;

        if (previous is not null)
        {
            await previous.CancelAsync();
        }

        return run;
    }

    /// <summary>Disposes the run; true when no newer run started after it.</summary>
    public bool End(CancellationTokenSource run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var latest = ReferenceEquals(_current, run);
        if (latest)
        {
            _current = null;
        }

        run.Dispose();
        return latest;
    }

    public void Dispose()
    {
        _current?.Cancel();
        _current?.Dispose();
        _current = null;
    }
}
