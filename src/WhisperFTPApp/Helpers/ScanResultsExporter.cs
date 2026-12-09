using WhisperFTPApp.Enums;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Helpers;

/// <summary>
/// Writes a text report of a Wi-Fi/FTP scan. Works on snapshots of the results, so the scan can keep
/// adding to the live collections on the UI thread while the file is written in the background.
/// </summary>
internal static class ScanResultsExporter
{
    private const string OpenSecurityType = "IEEE80211_Open";

    public static async Task WriteAsync(
        string path,
        IReadOnlyList<WifiNetwork> networks,
        IReadOnlyList<FtpServerInfo> ftpServers,
        DateTime generatedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(networks);
        ArgumentNullException.ThrowIfNull(ftpServers);

        var writer = new StreamWriter(path);
        await using (writer.ConfigureAwait(false))
        {
            await WriteHeaderAsync(writer, generatedAt).ConfigureAwait(false);
            await WriteStatisticsAsync(writer, networks, ftpServers).ConfigureAwait(false);
            await WriteFtpServersAsync(writer, ftpServers).ConfigureAwait(false);
            await WriteNetworksAsync(writer, networks).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task WriteHeaderAsync(StreamWriter writer, DateTime generatedAt)
    {
        await writer.WriteLineAsync("WiFi HYBRID Scan Results").ConfigureAwait(false);
        await writer.WriteLineAsync($"Generated: {generatedAt:yyyy-MM-dd HH:mm:ss}").ConfigureAwait(false);
        await writer.WriteLineAsync(new string('=', 70)).ConfigureAwait(false);
        await writer.WriteLineAsync().ConfigureAwait(false);
        await writer.WriteLineAsync("SCAN MODE: HYBRID (SMART CACHE)").ConfigureAwait(false);
        await writer.WriteLineAsync("• WiFi networks: Passive discovery").ConfigureAwait(false);
        await writer.WriteLineAsync("• FTP scanning: Active (current network only)").ConfigureAwait(false);
        await writer.WriteLineAsync("• Cache: Prevents redundant scans of same networks").ConfigureAwait(false);
        await writer.WriteLineAsync("• Connection: Remained stable throughout scan").ConfigureAwait(false);
        await writer.WriteLineAsync().ConfigureAwait(false);
    }

    private static async Task WriteStatisticsAsync(StreamWriter writer, IReadOnlyList<WifiNetwork> networks,
        IReadOnlyList<FtpServerInfo> ftpServers)
    {
        await writer.WriteLineAsync(new string('=', 70)).ConfigureAwait(false);
        await writer.WriteLineAsync("STATISTICS:").ConfigureAwait(false);
        await writer.WriteLineAsync(new string('-', 70)).ConfigureAwait(false);
        await writer.WriteLineAsync($"Total Networks Found: {networks.Count}").ConfigureAwait(false);
        await writer.WriteLineAsync($"Open Networks: {networks.Count(n => n.SecurityType == OpenSecurityType)}")
            .ConfigureAwait(false);
        await writer.WriteLineAsync($"FTP Servers Found: {ftpServers.Count}").ConfigureAwait(false);
        await writer.WriteLineAsync(
                $"Networks Requiring Connection: {networks.Count(n => n.ScanStatus == FtpScanStatus.RequiresConnection)}")
            .ConfigureAwait(false);
        await writer.WriteLineAsync().ConfigureAwait(false);
    }

    private static async Task WriteFtpServersAsync(StreamWriter writer, IReadOnlyList<FtpServerInfo> ftpServers)
    {
        if (ftpServers.Count == 0) return;

        await writer.WriteLineAsync(new string('=', 70)).ConfigureAwait(false);
        await writer.WriteLineAsync("FTP SERVERS FOUND (CURRENT NETWORK):").ConfigureAwait(false);
        await writer.WriteLineAsync(new string('-', 70)).ConfigureAwait(false);

        foreach (var server in ftpServers)
        {
            await writer.WriteLineAsync($"Server: {server.IpAddress}:{server.Port}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  Type: {server.ServerType}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  Anonymous Access: {server.IsAnonymousAllowed}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  SSL Support: {server.SupportsSSL}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  Response Time: {server.ResponseTime.TotalMilliseconds:F0}ms")
                .ConfigureAwait(false);
            await writer.WriteLineAsync($"  Banner: {server.ServerBanner}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  Discovered: {server.DiscoveredAt:HH:mm:ss}").ConfigureAwait(false);
            await writer.WriteLineAsync().ConfigureAwait(false);
        }
    }

    private static async Task WriteNetworksAsync(StreamWriter writer, IReadOnlyList<WifiNetwork> networks)
    {
        await writer.WriteLineAsync(new string('=', 70)).ConfigureAwait(false);
        await writer.WriteLineAsync("ALL DISCOVERED NETWORKS:").ConfigureAwait(false);
        await writer.WriteLineAsync(new string('-', 70)).ConfigureAwait(false);

        foreach (var network in networks.OrderByDescending(n => n.SignalStrength))
        {
            await writer.WriteLineAsync($"SSID: {network.SSID}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  BSSID: {network.BSSID}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  Signal Strength: {network.SignalStrength} dBm").ConfigureAwait(false);
            await writer.WriteLineAsync($"  Channel: {network.Channel}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  Security: {network.SecurityType}").ConfigureAwait(false);
            await writer.WriteLineAsync($"  FTP Scan Status: {network.ScanStatus}").ConfigureAwait(false);

            if (network.HasOpenFtp)
            {
                await writer.WriteLineAsync($"  FTP Server: {network.FtpServerAddress}").ConfigureAwait(false);
                await writer.WriteLineAsync($"  FTP Type: {network.FtpServerType}").ConfigureAwait(false);
            }

            if (network.IsConnected)
            {
                await writer.WriteLineAsync("  >>> CURRENT CONNECTION <<<").ConfigureAwait(false);
            }

            await writer.WriteLineAsync().ConfigureAwait(false);
        }
    }
}
