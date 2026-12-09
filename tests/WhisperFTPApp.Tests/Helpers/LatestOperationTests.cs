using WhisperFTPApp.Helpers;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class LatestOperationTests : IDisposable
{
    private readonly LatestOperation _operation = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _operation.Dispose();

    [Fact]
    public async Task BeginAsync_WhileARunIsInProgress_CancelsTheOlderRun()
    {
        // Arrange
        var older = await _operation.BeginAsync(CancellationToken);

        // Act
        var newer = await _operation.BeginAsync(CancellationToken);

        // Assert
        Assert.True(older.IsCancellationRequested);
        Assert.False(newer.IsCancellationRequested);
        _operation.End(older);
        _operation.End(newer);
    }

    [Fact]
    public async Task End_ReportsWhetherTheRunWasStillTheLatest()
    {
        // Arrange
        var older = await _operation.BeginAsync(CancellationToken);
        var newer = await _operation.BeginAsync(CancellationToken);

        // Act
        var olderWasLatest = _operation.End(older);
        var newerWasLatest = _operation.End(newer);

        // Assert: only the newer run may clear a busy flag
        Assert.False(olderWasLatest);
        Assert.True(newerWasLatest);
    }

    [Fact]
    public async Task BeginAsync_WhenTheCallerCancels_CancelsTheRun()
    {
        // Arrange
        using var caller = new CancellationTokenSource();
        var run = await _operation.BeginAsync(caller.Token);

        // Act
        await caller.CancelAsync();

        // Assert
        Assert.True(run.IsCancellationRequested);
        _operation.End(run);
    }
}
