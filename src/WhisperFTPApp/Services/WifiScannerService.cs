using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Net.NetworkInformation;
using NativeWifi;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Enums;
using WhisperFTPApp.Events;
using WhisperFTPApp.Helpers;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services.Interfaces;
using WhisperFTPApp.Utils;

namespace WhisperFTPApp.Services;

/// <summary>
/// Passive Wi-Fi discovery (repeated every few seconds until stopped) plus an active FTP scan of the subnet this
/// computer is connected to. Only one scan runs at a time; the networks it finds are raised as events, on
/// background threads.
/// </summary>
internal sealed class WifiScannerService : IWifiScannerService, IDisposable
{
    private const string OpenSecurity = "IEEE80211_Open";
    private static readonly TimeSpan ScanSettleTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RescanInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan FtpScanGracePeriod = TimeSpan.FromSeconds(2);

    private readonly Func<WlanClient> _clientFactory;
    private readonly TimeProvider _timeProvider;

    // Guards the caches and the current scan: the scan loop, its FTP scans and the UI thread all reach them.
    private readonly Lock _stateLock = new();
    private readonly Dictionary<string, WifiNetwork> _networkCache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ftpScannedNetworks = new(StringComparer.Ordinal);
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Borrowed reference: the running scan owns the source (using) and clears this field.")]
    private CancellationTokenSource? _currentScan;
    private WlanClient? _client;
    private int _scanning;
    private volatile bool _disposed;

    public event EventHandler<NetworkFoundEventArgs>? NetworkFound;
    public event EventHandler<NetworkConnectedEventArgs>? NetworkConnected;
    public event EventHandler<FtpServerFoundEventArgs>? FtpServerFound;
    public event EventHandler<FtpScanProgressEventArgs>? FtpScanProgress;

    // The WLAN API is not touched here: on PCs without Wi-Fi `new WlanClient()` throws, and this service is
    // created at startup together with the main window. The client is created on first use instead.
    public WifiScannerService(TimeProvider timeProvider)
        : this(static () => new WlanClient(), timeProvider)
    {
    }

    // Lets tests simulate a machine without Wi-Fi.
    internal WifiScannerService(Func<WlanClient> clientFactory, TimeProvider timeProvider)
    {
        _clientFactory = clientFactory;
        _timeProvider = timeProvider;
    }

    public async Task<List<WifiNetwork>> ScanNetworksAsync(ScanOptions options, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(options);

        // Two scans would share the caches and both start FTP scans of the same subnet.
        if (Interlocked.Exchange(ref _scanning, 1) == 1)
        {
            throw new InvalidOperationException("A Wi-Fi scan is already running.");
        }

        using var scan = CancellationTokenSource.CreateLinkedTokenSource(token);
        lock (_stateLock)
        {
            _currentScan = scan;
        }

        var networks = new Dictionary<string, WifiNetwork>(StringComparer.Ordinal);
        var ftpScans = new List<Task>();
        var started = _timeProvider.GetTimestamp();

        try
        {
            var client = GetClient();
            var current = FindCurrentConnection(client);
            StaticFileLogger.LogInformation(
                $"Starting Wi-Fi scan; connected to {current?.Ssid ?? "no network"}, " +
                $"anonymous FTP login {(options.TryAnonymousLogin ? "on" : "off")}");

            while (true)
            {
                foreach (WlanClient.WlanInterface wlanInterface in client.Interfaces)
                {
                    await ScanInterfaceAsync(wlanInterface, current, options, networks, ftpScans, scan.Token)
                        .ConfigureAwait(false);
                }

                await Task.Delay(RescanInterval, _timeProvider, scan.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested)
        {
            StaticFileLogger.LogInformation("Wi-Fi scan stopped");
        }
        finally
        {
            lock (_stateLock)
            {
                _currentScan = null;
            }

            // The FTP scans share this token: stop them and give them a moment to finish their probes.
            await scan.CancelAsync().ConfigureAwait(false);
            await WaitForFtpScansAsync(ftpScans).ConfigureAwait(false);
            Interlocked.Exchange(ref _scanning, 0);

            StaticFileLogger.LogInformation(
                $"Wi-Fi scan finished after {_timeProvider.GetElapsedTime(started).TotalSeconds:F1} s: " +
                $"{networks.Count} networks, {networks.Values.Count(n => n.SecurityType == OpenSecurity)} open, " +
                $"{networks.Values.Count(n => n.HasOpenFtp)} with FTP");
        }

        return [.. networks.Values];
    }

    private async Task ScanInterfaceAsync(WlanClient.WlanInterface wlanInterface, CurrentConnection? current,
        ScanOptions options, Dictionary<string, WifiNetwork> networks, List<Task> ftpScans,
        CancellationToken cancellationToken)
    {
        try
        {
            wlanInterface.Scan();
            await Task.Delay(ScanSettleTime, _timeProvider, cancellationToken).ConfigureAwait(false);

            var securityTypes = NetworkUtils.GetSecurityTypes(wlanInterface);
            foreach (var entry in wlanInterface.GetNetworkBssList())
            {
                cancellationToken.ThrowIfCancellationRequested();

                var network = UpdateNetwork(entry, securityTypes);
                networks[network.BSSID] = network;

                var isCurrent = current is not null && network.SSID == current.Ssid;
                network.IsConnected = isCurrent;
                NetworkFound?.Invoke(this, new NetworkFoundEventArgs(network));

                if (isCurrent)
                {
                    NetworkConnected?.Invoke(this, new NetworkConnectedEventArgs(network));
                    if (TryClaimFtpScan(network.SSID))
                    {
                        ftpScans.Add(Task.Run(
                            () => ScanCurrentNetworkForFtpAsync(network, current!, options, cancellationToken),
                            cancellationToken));
                    }
                }
                else if (network.SecurityType == OpenSecurity)
                {
                    network.ScanStatus = FtpScanStatus.RequiresConnection;
                }
            }
        }
        catch (Win32Exception ex) when (IsAccessDenied(ex))
        {
            // Location access was turned off during the scan: every adapter will refuse the same way.
            throw LocationAccessDenied(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One failing adapter (unplugged, driver error) must not end the scan of the others.
            StaticFileLogger.LogError($"Error scanning interface {wlanInterface.InterfaceName}: {ex.Message}");
        }
    }

    private WifiNetwork UpdateNetwork(Wlan.WlanBssEntry entry, Dictionary<string, string> securityTypes)
    {
        var bssid = NetworkUtils.GetMacAddress(entry.dot11Bssid);
        var ssid = NetworkUtils.GetStringForSSID(entry.dot11Ssid);
        var now = _timeProvider.GetLocalNow().DateTime;

        lock (_stateLock)
        {
            if (_networkCache.TryGetValue(bssid, out var cached))
            {
                cached.SignalStrength = entry.rssi;
                cached.LastSeen = now;
                return cached;
            }

            var network = new WifiNetwork
            {
                SSID = ssid,
                BSSID = bssid,
                SignalStrength = entry.rssi,
                Channel = NetworkUtils.GetChannelFromFrequency(entry.chCenterFrequency),
                SecurityType = securityTypes.GetValueOrDefault(ssid, "Unknown"),
                LastSeen = now,
                IpAddress = string.Empty,
                ScanStatus = FtpScanStatus.NotScanned,
            };
            _networkCache[bssid] = network;
            return network;
        }
    }

    // The FTP scan of a network runs once per session (until ClearScanCache), not on every Wi-Fi rescan.
    private bool TryClaimFtpScan(string ssid)
    {
        lock (_stateLock)
        {
            return _ftpScannedNetworks.Add(ssid);
        }
    }

    private async Task ScanCurrentNetworkForFtpAsync(WifiNetwork network, CurrentConnection current,
        ScanOptions options, CancellationToken cancellationToken)
    {
        try
        {
            var unicast = current.Adapter is null ? null : NetworkUtils.GetIPv4Unicast(current.Adapter);
            if (current.Adapter is null || unicast is null)
            {
                StaticFileLogger.LogWarning($"No IPv4 address for {network.SSID}; FTP scan skipped");
                network.ScanStatus = FtpScanStatus.Error;
                return;
            }

            PopulateNetworkInfo(network, current.Adapter, unicast);
            network.ScanStatus = FtpScanStatus.Scanning;

            var hosts = SubnetHosts.Enumerate(unicast.Address, unicast.IPv4Mask);
            StaticFileLogger.LogInformation($"FTP scan of {network.SSID}: {hosts.Count} hosts");

            // Reported every FtpScanConcurrency hosts (one batch of parallel probes), not on every host: a /22 has
            // over a thousand, and each report is a UI update.
            var scanned = 0;
            FtpScanProgress?.Invoke(this, new FtpScanProgressEventArgs(network, 0, hosts.Count));

            var found = new ConcurrentBag<FtpServerInfo>();
            var parallel = new ParallelOptions
            {
                MaxDegreeOfParallelism = AppConstants.FtpScanConcurrency,
                CancellationToken = cancellationToken,
            };
            await Parallel.ForEachAsync(hosts, parallel, async (host, ct) =>
            {
                var probeStarted = _timeProvider.GetTimestamp();
                FtpProbeResult? probe;
                try
                {
                    probe = await FtpProbe.ProbeAsync(host, AppConstants.DefaultFtpPort, options.TryAnonymousLogin,
                        ProbeTimeout, ct).ConfigureAwait(false);
                }
                finally
                {
                    var done = Interlocked.Increment(ref scanned);
                    if (done == hosts.Count || done % AppConstants.FtpScanConcurrency == 0)
                    {
                        FtpScanProgress?.Invoke(this, new FtpScanProgressEventArgs(network, done, hosts.Count));
                    }
                }

                if (probe is null)
                {
                    return;
                }

                var server = new FtpServerInfo
                {
                    IpAddress = host.ToString(),
                    Port = AppConstants.DefaultFtpPort,
                    ServerBanner = probe.Banner,
                    ServerType = FtpProbe.GetServerType(probe.Banner),
                    SupportsSSL = probe.SupportsTls,
                    IsAnonymousAllowed = probe.AnonymousAllowed,
                    ResponseTime = _timeProvider.GetElapsedTime(probeStarted),
                    DiscoveredAt = _timeProvider.GetLocalNow().DateTime,
                };
                found.Add(server);
                StaticFileLogger.LogInformation(
                    $"FTP server at {server.IpAddress}: {server.ServerType}, TLS {server.SupportsSSL}, " +
                    $"anonymous {server.IsAnonymousAllowed?.ToString() ?? "not checked"}");
                FtpServerFound?.Invoke(this, new FtpServerFoundEventArgs(network, server));
            }).ConfigureAwait(false);

            RecordFtpResult(network, found);
            NetworkFound?.Invoke(this, new NetworkFoundEventArgs(network));
        }
        catch (OperationCanceledException)
        {
            network.ScanStatus = FtpScanStatus.NotScanned;
        }
        catch (Exception ex)
        {
            network.ScanStatus = FtpScanStatus.Error;
            StaticFileLogger.LogError($"FTP scan of {network.SSID} failed: {ex.Message}");
        }
    }

    private static void RecordFtpResult(WifiNetwork network, ConcurrentBag<FtpServerInfo> found)
    {
        if (found.IsEmpty)
        {
            network.ScanStatus = FtpScanStatus.NotFound;
            return;
        }

        var main = found.OrderBy(server => Version.TryParse(server.IpAddress, out var v) ? v : null).First();
        network.HasOpenFtp = true;
        network.ScanStatus = FtpScanStatus.Found;
        network.ConnectedDevices = found.Count;
        network.FtpServerAddress = main.IpAddress;
        network.FtpPort = main.Port;
        network.FtpBanner = main.ServerBanner;
        network.FtpServerType = main.ServerType;
        network.FtpRequiresAuth = main.IsAnonymousAllowed != true;
        network.FtpResponseTime = main.ResponseTime;
    }

    private static void PopulateNetworkInfo(WifiNetwork network, NetworkInterface adapter,
        UnicastIPAddressInformation unicast)
    {
        network.IpAddress = unicast.Address.ToString();
        network.SubnetMask = unicast.IPv4Mask.ToString();
        network.Gateway = adapter.GetIPProperties().GatewayAddresses.FirstOrDefault()?.Address.ToString();
        network.Speed = (adapter.Speed / 1_000_000.0) switch
        {
            < 1 => NetworkSpeed.Slow,
            < 10 => NetworkSpeed.Medium,
            < 100 => NetworkSpeed.Fast,
            _ => NetworkSpeed.VeryFast,
        };
    }

    private static async Task WaitForFtpScansAsync(List<Task> ftpScans)
    {
        try
        {
            await Task.WhenAll(ftpScans).WaitAsync(FtpScanGracePeriod).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            StaticFileLogger.LogWarning("FTP scans did not stop within the grace period");
        }
    }

    // Read at the start of every scan, so the SSID and address follow network changes made after startup.
    private static CurrentConnection? FindCurrentConnection(WlanClient client)
    {
        foreach (WlanClient.WlanInterface wlanInterface in client.Interfaces)
        {
            try
            {
                if (wlanInterface.InterfaceState == Wlan.WlanInterfaceState.Connected)
                {
                    var ssid = NetworkUtils.GetStringForSSID(
                        wlanInterface.CurrentConnection.wlanAssociationAttributes.dot11Ssid);
                    return new CurrentConnection(ssid, NetworkUtils.FindAdapter(wlanInterface.InterfaceGuid));
                }
            }
            catch (Win32Exception ex)
            {
                StaticFileLogger.LogWarning($"Cannot read the connection of {wlanInterface.InterfaceName}: {ex.Message}");
            }
        }

        return null;
    }

    private WlanClient GetClient()
    {
        if (_client is not null)
        {
            return _client;
        }

        try
        {
            _client = _clientFactory();
            return _client;
        }
        catch (Win32Exception ex) when (IsAccessDenied(ex))
        {
            throw LocationAccessDenied(ex);
        }
        catch (Exception ex) when (ex is Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            StaticFileLogger.LogWarning($"Wi-Fi is not available: {ex.Message}");
            throw new WifiUnavailableException("Wi-Fi is not available on this computer.", ex);
        }
    }

    private const int ErrorAccessDenied = 5;

    private static bool IsAccessDenied(Win32Exception exception) => exception.NativeErrorCode == ErrorAccessDenied;

    private static WifiUnavailableException LocationAccessDenied(Win32Exception exception)
    {
        StaticFileLogger.LogWarning(
            $"Windows denied access to Wi-Fi networks ({exception.Message}); location access is probably off");
        return new WifiUnavailableException("Windows denied access to Wi-Fi networks.", exception,
            WifiUnavailableReason.LocationAccessDenied);
    }

    public void StopScan()
    {
        CancellationTokenSource? scan;
        lock (_stateLock)
        {
            scan = _currentScan;
        }

        // Cancel outside the lock: cancellation runs the scan's continuations, which take the lock themselves.
        try
        {
            scan?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The scan finished (and disposed its source) in the meantime: nothing left to stop.
        }
    }

    public void ClearScanCache()
    {
        lock (_stateLock)
        {
            _ftpScannedNetworks.Clear();
            _networkCache.Clear();
        }

        StaticFileLogger.LogInformation("Scan cache cleared");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopScan();
    }

    private sealed record CurrentConnection(string Ssid, NetworkInterface? Adapter);
}
