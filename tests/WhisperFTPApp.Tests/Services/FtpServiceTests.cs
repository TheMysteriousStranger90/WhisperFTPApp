using System.Net;
using System.Net.Sockets;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

/// <summary>
/// Session handling of <see cref="FtpService"/> without a real FTP server. Where a socket is needed, a local
/// listener accepts the connection and never answers, which keeps <c>ConnectAsync</c> busy.
/// </summary>
public sealed class FtpServiceTests : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private FtpService _service = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(CancellationToken);
        _service = new FtpService(new CertificateTrustStore(_database.ContextFactory, TimeProvider.System),
            TimeProvider.System);
    }

    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync();
        _database.Dispose();
    }

    [Fact]
    public async Task ListDirectoryAsync_BeforeConnect_ThrowsInsteadOfConnectingSilently()
    {
        // Act
        var exception = await Record.ExceptionAsync(
            () => _service.ListDirectoryAsync(CreateConfiguration(21), "/", CancellationToken));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task FileExistsAsync_WhenNotConnected_ThrowsInsteadOfReportingMissingFile()
    {
        // Act: "false" here would let an upload overwrite a file nobody checked
        var exception = await Record.ExceptionAsync(
            () => _service.FileExistsAsync(CreateConfiguration(21), "/report.pdf", CancellationToken));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task DisconnectAsync_WhenNeverConnected_Completes()
    {
        // Act
        var exception = await Record.ExceptionAsync(() => _service.DisconnectAsync(CancellationToken));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task Operations_AfterDisposeAsync_ThrowObjectDisposedException()
    {
        // Arrange
        await _service.DisposeAsync();

        // Act
        var connect = await Record.ExceptionAsync(() => _service.ConnectAsync(CreateConfiguration(21), CancellationToken));
        var list = await Record.ExceptionAsync(
            () => _service.ListDirectoryAsync(CreateConfiguration(21), "/", CancellationToken));

        // Assert
        Assert.IsType<ObjectDisposedException>(connect);
        Assert.IsType<ObjectDisposedException>(list);
    }

    [Fact]
    public async Task ListDirectoryAsync_WhileConnectIsInProgress_WaitsForTheSessionAndDoesNotReconnect()
    {
        // Arrange: a "server" that accepts the TCP connection but never sends the FTP greeting
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var configuration = CreateConfiguration(((IPEndPoint)listener.LocalEndpoint).Port);
        using var connectCancellation = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);

        var connect = _service.ConnectAsync(configuration, connectCancellation.Token);
        using var acceptedClient = await listener.AcceptTcpClientAsync(CancellationToken);

        // Act
        var list = _service.ListDirectoryAsync(configuration, "/", CancellationToken);
        var finishedFirst = await Task.WhenAny(list, Task.Delay(TimeSpan.FromMilliseconds(300), CancellationToken));

        await connectCancellation.CancelAsync();
        var connectError = await Record.ExceptionAsync(() => connect);
        var listError = await Record.ExceptionAsync(() => list);

        // Assert
        Assert.NotSame(list, finishedFirst); // the listing waited while ConnectAsync held the session
        Assert.IsType<OperationCanceledException>(connectError, exactMatch: false);
        Assert.IsType<InvalidOperationException>(listError); // no silent connect after the failed one
    }

    private static FtpConfiguration CreateConfiguration(int port) => new()
    {
        FtpAddress = "127.0.0.1",
        Username = "user",
        Password = "secret",
        Port = port,
        EnableSsl = false,
        Timeout = 10_000,
        MaxRetries = 1,
    };
}
