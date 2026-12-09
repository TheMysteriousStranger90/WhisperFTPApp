using System.Reactive.Concurrency;
using ReactiveUI.Reactive;
using WhisperFTPApp.Tests;

[assembly: AssemblyFixture(typeof(ReactiveSchedulerFixture))]

namespace WhisperFTPApp.Tests;

/// <summary>
/// Runs "main thread" work of the view models on the calling thread, as ReactiveUI 22 did by itself in unit tests.
/// ReactiveUI 28 defaults to an asynchronous sequencer when no UI platform is set up, so a status message or a
/// command's IsExecuting would arrive after the assertion that looks for it. The app uses Avalonia's dispatcher.
/// </summary>
public sealed class ReactiveSchedulerFixture
{
    public ReactiveSchedulerFixture()
    {
        RxSchedulers.MainThreadScheduler = CurrentThreadScheduler.Instance;
    }
}
