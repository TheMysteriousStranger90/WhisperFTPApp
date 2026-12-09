using WhisperFTPApp.Helpers;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class ScanResultsExporterTests : IDisposable
{
    private readonly TempDirectory _directory = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task WriteAsync_WritesStatisticsServersAndNetworks()
    {
        // Arrange
        var path = Path.Combine(_directory.Path, "scan.txt");
        var network = FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55");
        network.IsConnected = true;
        var server = new FtpServerInfo { IpAddress = "192.168.1.10", Port = 21, ServerType = "vsftpd" };

        // Act
        await ScanResultsExporter.WriteAsync(path, [network], [server], new DateTime(2026, 12, 9, 10, 30, 0),
            CancellationToken);

        // Assert
        var report = await File.ReadAllTextAsync(path, CancellationToken);
        Assert.Contains("Generated: 2026-12-09 10:30:00", report, StringComparison.Ordinal);
        Assert.Contains("Total Networks Found: 1", report, StringComparison.Ordinal);
        Assert.Contains("Server: 192.168.1.10:21", report, StringComparison.Ordinal);
        Assert.Contains("SSID: HomeNet", report, StringComparison.Ordinal);
        Assert.Contains(">>> CURRENT CONNECTION <<<", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteAsync_WithoutFtpServers_OmitsTheServersSection()
    {
        // Arrange
        var path = Path.Combine(_directory.Path, "scan.txt");

        // Act
        await ScanResultsExporter.WriteAsync(path, [], [], new DateTime(2026, 12, 9), CancellationToken);

        // Assert
        var report = await File.ReadAllTextAsync(path, CancellationToken);
        Assert.DoesNotContain("FTP SERVERS FOUND", report, StringComparison.Ordinal);
        Assert.Contains("FTP Servers Found: 0", report, StringComparison.Ordinal);
    }
}
