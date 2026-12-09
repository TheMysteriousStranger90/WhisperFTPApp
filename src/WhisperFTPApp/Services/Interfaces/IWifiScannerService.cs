using WhisperFTPApp.Events;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Services.Interfaces;

public interface IWifiScannerService
{
    event EventHandler<NetworkFoundEventArgs>? NetworkFound;
    event EventHandler<NetworkConnectedEventArgs>? NetworkConnected;
    event EventHandler<FtpServerFoundEventArgs>? FtpServerFound;

    /// <summary>Scans until <paramref name="token"/> is cancelled or <see cref="StopScan"/> is called.</summary>
    /// <exception cref="InvalidOperationException">Another scan is already running.</exception>
    Task<List<WifiNetwork>> ScanNetworksAsync(ScanOptions options, CancellationToken token);
    Task<bool> ConnectToNetworkAsync(string ssid, CancellationToken cancellationToken = default);
    void StopScan();
    void ClearScanCache();
}
