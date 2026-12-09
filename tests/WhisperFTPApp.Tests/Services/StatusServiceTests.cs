using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class StatusServiceTests : IDisposable
{
    private readonly StatusService _service = new();

    public void Dispose() => _service.Dispose();

    [Fact]
    public void Report_DeliversMessagesInOrder()
    {
        // Arrange
        var received = new List<string>();
        using var subscription = _service.Messages.Subscribe(received.Add);

        // Act
        _service.Report("Connecting...");
        _service.Report("Connected");

        // Assert
        Assert.Equal(["Connecting...", "Connected"], received);
    }

    [Fact]
    public void Report_AfterDispose_IsIgnored()
    {
        // Arrange: a connect or transfer may finish while the app is closing
        _service.Dispose();

        // Act
        var error = Record.Exception(() => _service.Report("Connection error: cancelled"));

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task Report_FromManyThreads_DeliversEveryMessage()
    {
        // Arrange
        var received = 0;
        using var subscription = _service.Messages.Subscribe(_ => Interlocked.Increment(ref received));

        // Act
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                _service.Report("progress");
            }
        }, TestContext.Current.CancellationToken)));

        // Assert
        Assert.Equal(8000, received);
    }
}
