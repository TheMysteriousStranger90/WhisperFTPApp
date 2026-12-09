using WhisperFTPApp.Models;

namespace WhisperFTPApp.Events;

/// <summary>How far the FTP scan of the connected network has come: hosts probed out of hosts in the subnet.</summary>
public sealed class FtpScanProgressEventArgs(WifiNetwork network, int scannedHosts, int totalHosts) : EventArgs
{
    public WifiNetwork Network { get; } = network;
    public int ScannedHosts { get; } = scannedHosts;
    public int TotalHosts { get; } = totalHosts;
}
