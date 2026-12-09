using System.Net;
using System.Net.Sockets;
using WhisperFTPApp.Helpers;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class FtpProbeTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProbeAsync_ForAServerWithExplicitTls_ReportsTheBannerAndTls()
    {
        // Arrange
        await using var server = new FakeFtpControlServer("220 ProFTPD 1.3.8 Server ready",
            new() { ["AUTH"] = "234 AUTH TLS successful" });

        // Act
        var result = await FtpProbe.ProbeAsync(IPAddress.Loopback, server.Port, tryAnonymousLogin: false, Timeout,
            CancellationToken);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("ProFTPD 1.3.8 Server ready", result.Banner);
        Assert.True(result.SupportsTls);
        Assert.Equal("ProFTPD", FtpProbe.GetServerType(result.Banner));
    }

    [Fact]
    public async Task ProbeAsync_WithoutTheAnonymousOption_NeverLogsIn()
    {
        // Arrange
        await using var server = new FakeFtpControlServer("220 Ready",
            new() { ["AUTH"] = "502 Not implemented", ["USER"] = "331 Password please", ["PASS"] = "230 Hi" });

        // Act
        var result = await FtpProbe.ProbeAsync(IPAddress.Loopback, server.Port, tryAnonymousLogin: false, Timeout,
            CancellationToken);

        // Assert: the old scanner logged in as anonymous to every server it found, unasked
        Assert.NotNull(result);
        Assert.False(result.SupportsTls);
        Assert.Null(result.AnonymousAllowed);
        Assert.DoesNotContain(server.Commands, command => command.StartsWith("USER", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("230 Hi", true)]
    [InlineData("530 Login incorrect", false)]
    public async Task ProbeAsync_WithTheAnonymousOption_ReportsWhetherTheLoginWorked(string passReply, bool expected)
    {
        // Arrange
        await using var server = new FakeFtpControlServer("220 Ready",
            new() { ["USER"] = "331 Password please", ["PASS"] = passReply, ["QUIT"] = "221 Bye" });

        // Act
        var result = await FtpProbe.ProbeAsync(IPAddress.Loopback, server.Port, tryAnonymousLogin: true, Timeout,
            CancellationToken);

        // Assert
        Assert.Equal(expected, result?.AnonymousAllowed);
        Assert.Contains("USER anonymous", server.Commands);
    }

    [Fact]
    public async Task ProbeAsync_ReadsAMultiLineGreeting()
    {
        // Arrange
        await using var server = new FakeFtpControlServer("220-Welcome\n220-to the archive\n220 FileZilla Server",
            new() { ["AUTH"] = "234 OK" });

        // Act
        var result = await FtpProbe.ProbeAsync(IPAddress.Loopback, server.Port, tryAnonymousLogin: false, Timeout,
            CancellationToken);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Welcome to the archive FileZilla Server", result.Banner);
        Assert.True(result.SupportsTls);
    }

    [Fact]
    public async Task ProbeAsync_WhenTheListenerDoesNotGreetLikeFtp_ReturnsNull()
    {
        // Arrange: an open port that answers something else, e.g. an SSH server
        await using var server = new FakeFtpControlServer("SSH-2.0-OpenSSH_9.6", []);

        // Act
        var result = await FtpProbe.ProbeAsync(IPAddress.Loopback, server.Port, tryAnonymousLogin: false, Timeout,
            CancellationToken);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ProbeAsync_WhenTheListenerStaysSilent_ReturnsNullAfterTheTimeout()
    {
        // Arrange
        await using var server = new FakeFtpControlServer(greeting: null, []);

        // Act
        var result = await FtpProbe.ProbeAsync(IPAddress.Loopback, server.Port, tryAnonymousLogin: false,
            TimeSpan.FromMilliseconds(300), CancellationToken);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ProbeAsync_WhenNothingListens_ReturnsNull()
    {
        // Arrange: a port that was free a moment ago
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        // Act
        var result = await FtpProbe.ProbeAsync(IPAddress.Loopback, port, tryAnonymousLogin: false, Timeout,
            CancellationToken);

        // Assert
        Assert.Null(result);
    }

    [Theory]
    [InlineData(null, "Unknown")]
    [InlineData("vsFTPd 3.0.5", "vsftpd")]
    [InlineData("Microsoft FTP Service", "Microsoft IIS FTP")]
    [InlineData("Welcome", "Generic FTP Server")]
    public void GetServerType_RecognizesCommonServers(string? banner, string expected)
    {
        // Act & Assert
        Assert.Equal(expected, FtpProbe.GetServerType(banner));
    }
}
