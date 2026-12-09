namespace WhisperFTPApp.Services.Interfaces;

/// <summary>
/// The status bar line: any part of the app reports a message, the file manager page shows the latest one.
/// Replaces the separate StatusChanged events each view model used to raise.
/// </summary>
public interface IStatusService
{
    /// <summary>Every reported message, in order. Observers may be called on the reporting thread.</summary>
    IObservable<string> Messages { get; }

    void Report(string message);
}
