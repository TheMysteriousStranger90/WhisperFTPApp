using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Extensions;

public sealed class ReactiveCommandExtensionsTests
{
    [Fact]
    public async Task ReportErrorsTo_WhenACommandThrows_ShowsALocalizedMessageWithTheError()
    {
        // Arrange
        using var command = ReactiveCommand.Create(() => throw new IOException("disk not ready"));
        using var subscriptions = new CompositeDisposable();
        var shown = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        subscriptions.ReportErrorsTo(
            new LocalizationService(), message => shown.TrySetResult(message), (command, "TestCommand"));

        // Act
        await Record.ExceptionAsync(async () => await command.Execute());

        // Assert
        var message = await shown.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal("Operation failed: disk not ready", message);
    }

    [Fact]
    public async Task ReportErrorsTo_ReportsEveryGivenCommand()
    {
        // Arrange
        using var first = ReactiveCommand.Create(() => throw new InvalidOperationException("first"));
        using var second = ReactiveCommand.CreateFromTask(() => Task.FromException(new InvalidOperationException("second")));
        using var subscriptions = new CompositeDisposable();
        var messages = new List<string>();
        var bothShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        subscriptions.ReportErrorsTo(
            new LocalizationService(),
            message =>
            {
                lock (messages)
                {
                    messages.Add(message);
                    if (messages.Count == 2) bothShown.TrySetResult();
                }
            },
            (first, "First"),
            (second, "Second"));

        // Act
        await Record.ExceptionAsync(async () => await first.Execute());
        await Record.ExceptionAsync(async () => await second.Execute());

        // Assert
        await bothShown.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Contains(messages, m => m.EndsWith("first", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.EndsWith("second", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReportErrorsTo_ForASucceedingCommand_ShowsNothing()
    {
        // Arrange
        using var command = ReactiveCommand.Create(() => Unit.Default);
        using var subscriptions = new CompositeDisposable();
        var messages = new List<string>();
        subscriptions.ReportErrorsTo(
            new LocalizationService(), messages.Add, (command, "TestCommand"));

        // Act
        await command.Execute();

        // Assert
        Assert.Empty(messages);
    }
}
