using WhisperFTPApp.Events;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Tests;

/// <summary>
/// Stands in for the Wi-Fi hardware boundary: tests raise the scanner's events themselves, from any thread.
/// </summary>
internal sealed class FakeWifiScanner : IWifiScannerService
{
    public event EventHandler<NetworkFoundEventArgs>? NetworkFound;
    public event EventHandler<NetworkConnectedEventArgs>? NetworkConnected;
    public event EventHandler<FtpServerFoundEventArgs>? FtpServerFound;
    public event EventHandler<FtpScanProgressEventArgs>? FtpScanProgress;

    public int SubscriberCount =>
        (NetworkFound?.GetInvocationList().Length ?? 0)
        + (NetworkConnected?.GetInvocationList().Length ?? 0)
        + (FtpServerFound?.GetInvocationList().Length ?? 0)
        + (FtpScanProgress?.GetInvocationList().Length ?? 0);

    public void RaiseNetworkFound(WifiNetwork network) => NetworkFound?.Invoke(this, new NetworkFoundEventArgs(network));

    public void RaiseNetworkConnected(WifiNetwork network) =>
        NetworkConnected?.Invoke(this, new NetworkConnectedEventArgs(network));

    public void RaiseFtpScanProgress(WifiNetwork network, int scanned, int total) =>
        FtpScanProgress?.Invoke(this, new FtpScanProgressEventArgs(network, scanned, total));

    public void RaiseFtpServerFound(WifiNetwork network, FtpServerInfo server) =>
        FtpServerFound?.Invoke(this, new FtpServerFoundEventArgs(network, server));

    /// <summary>The options of the last scan started.</summary>
    public ScanOptions? LastOptions { get; private set; }

    /// <summary>When set, the next scans fail with it (e.g. Windows denying Wi-Fi access).</summary>
    public Exception? ScanError { get; set; }

    public Task<List<WifiNetwork>> ScanNetworksAsync(ScanOptions options, CancellationToken token)
    {
        LastOptions = options;
        return ScanError is null
            ? Task.FromResult(new List<WifiNetwork>())
            : Task.FromException<List<WifiNetwork>>(ScanError);
    }

    public void StopScan()
    {
    }

    public void ClearScanCache()
    {
    }

    public static WifiNetwork CreateNetwork(string ssid, string bssid) => new()
    {
        SSID = ssid,
        BSSID = bssid,
        SecurityType = "WPA2",
        IpAddress = "192.168.1.78",
    };
}
