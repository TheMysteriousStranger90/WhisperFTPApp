using WhisperFTPApp.Events;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Services.Interfaces;

public interface IWifiScannerService
{
    event EventHandler<NetworkFoundEventArgs>? NetworkFound;
    event EventHandler<NetworkConnectedEventArgs>? NetworkConnected;
    event EventHandler<FtpServerFoundEventArgs>? FtpServerFound;

    /// <summary>Hosts probed so far by the FTP scan: at its start, every few hosts and when it ends.</summary>
    event EventHandler<FtpScanProgressEventArgs>? FtpScanProgress;

    /// <summary>Scans until <paramref name="token"/> is cancelled or <see cref="StopScan"/> is called.</summary>
    /// <exception cref="InvalidOperationException">Another scan is already running.</exception>
    Task<List<WifiNetwork>> ScanNetworksAsync(ScanOptions options, CancellationToken token);
    void StopScan();
    void ClearScanCache();
}
