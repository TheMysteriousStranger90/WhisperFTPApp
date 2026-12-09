using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Enums;
using WhisperFTPApp.Events;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Helpers;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.ViewModels;

internal sealed class ScanWindowViewModel : ReactiveObject, IDisposable
{
    private readonly IWifiScannerService _wifiScanner;
    private readonly ObservableCollection<WifiNetwork> _networks = [];
    private readonly ObservableCollection<WifiNetwork> _connectedNetworks = [];
    private readonly ObservableCollection<FtpServerInfo> _ftpServers = [];
    private bool _isScanning;
    private CancellationTokenSource? _cts;
    private string _statusMessage;
    private double _scanProgress;
    private bool _disposed;
    private WifiNetwork? _selectedNetwork;
    private FtpServerInfo? _selectedFtpServer;
    private int _foundNetworksCount;
    private int _scannedHostsCount;
    private int _totalHostsCount;
    private int _foundFtpServersCount;
    private string _scanMode;
    private bool _tryAnonymousLogin;
    private readonly TimeProvider _timeProvider;
    private readonly IShellLauncher _shell;
    private bool _isLocationAccessDenied;

    // Scanner events subscriptions; disposing them also drops callbacks still queued for the UI thread.
    private readonly CompositeDisposable _subscriptions = new();
    private readonly ILocalizer _localizer;

    public ScanWindowViewModel(IWifiScannerService wifiScanner, ILocalizer localizer, TimeProvider timeProvider,
        IShellLauncher shell)
        : this(wifiScanner, localizer, timeProvider, shell, RxSchedulers.MainThreadScheduler)
    {
    }

    /// <param name="uiScheduler">Where scanner events are handled; the scanner raises them on background threads.</param>
    internal ScanWindowViewModel(IWifiScannerService wifiScanner, ILocalizer localizer, TimeProvider timeProvider,
        IShellLauncher shell, IScheduler uiScheduler)
    {
        _shell = shell;
        _localizer = localizer;
        _timeProvider = timeProvider;
        _statusMessage = localizer.GetString("ScanReady");
        _scanMode = localizer.GetString("ScanModeHybrid");
        _wifiScanner = wifiScanner ?? throw new ArgumentNullException(nameof(wifiScanner));

        // The scanner raises its events on background threads; bound collections may only change on the UI thread.
        _subscriptions.Add(Observable
            .FromEventPattern<NetworkFoundEventArgs>(h => wifiScanner.NetworkFound += h, h => wifiScanner.NetworkFound -= h)
            .ObserveOn(uiScheduler)
            .Subscribe(e => OnNetworkFound(e.EventArgs)));
        _subscriptions.Add(Observable
            .FromEventPattern<NetworkConnectedEventArgs>(
                h => wifiScanner.NetworkConnected += h, h => wifiScanner.NetworkConnected -= h)
            .ObserveOn(uiScheduler)
            .Subscribe(e => OnNetworkConnected(e.EventArgs)));
        _subscriptions.Add(Observable
            .FromEventPattern<FtpServerFoundEventArgs>(
                h => wifiScanner.FtpServerFound += h, h => wifiScanner.FtpServerFound -= h)
            .ObserveOn(uiScheduler)
            .Subscribe(e => OnFtpServerFound(e.EventArgs)));
        _subscriptions.Add(Observable
            .FromEventPattern<FtpScanProgressEventArgs>(
                h => wifiScanner.FtpScanProgress += h, h => wifiScanner.FtpScanProgress -= h)
            .ObserveOn(uiScheduler)
            .Subscribe(e => OnFtpScanProgress(e.EventArgs)));

        StartScanCommand = ReactiveCommand.CreateFromTask(
            StartScanAsync,
            this.WhenAnyValue(x => x.IsScanning, scanning => !scanning));

        StopScanCommand = ReactiveCommand.Create(
            StopScan,
            this.WhenAnyValue(x => x.IsScanning));

        var canConnectToFtp = this.WhenAnyValue(x => x.SelectedFtpServer)
            .Select(server => server != null);

        ConnectToFtpServerCommand = ReactiveCommand.Create(
            ConnectToFtpServer,
            canConnectToFtp);

        ExportResultsCommand = ReactiveCommand.CreateFromTask(ExportResultsAsync);
        ClearResultsCommand = ReactiveCommand.Create(ClearResults);
        RefreshNetworkListCommand = ReactiveCommand.Create(RefreshNetworkList);
        OpenLocationSettingsCommand = ReactiveCommand.Create(() => _shell.Open(LocationSettingsUri));

        _subscriptions.ReportErrorsTo(
            _localizer,
            message => StatusMessage = message,
            (StartScanCommand, nameof(StartScanCommand)),
            (StopScanCommand, nameof(StopScanCommand)),
            (ConnectToFtpServerCommand, nameof(ConnectToFtpServerCommand)),
            (ExportResultsCommand, nameof(ExportResultsCommand)),
            (ClearResultsCommand, nameof(ClearResultsCommand)),
            (RefreshNetworkListCommand, nameof(RefreshNetworkListCommand)),
            (OpenLocationSettingsCommand, nameof(OpenLocationSettingsCommand)));
    }

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> StopScanCommand { get; }
    public ReactiveCommand<Unit, Unit> ConnectToFtpServerCommand { get; }
    public ReactiveCommand<Unit, Unit> ExportResultsCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearResultsCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshNetworkListCommand { get; }

    /// <summary>Opens Settings → Privacy &amp; security → Location, where Wi-Fi scanning can be allowed.</summary>
    public ReactiveCommand<Unit, Unit> OpenLocationSettingsCommand { get; }

    internal const string LocationSettingsUri = "ms-settings:privacy-location";

    /// <summary>The last scan failed because Windows denies Wi-Fi access while location access is off.</summary>
    public bool IsLocationAccessDenied
    {
        get => _isLocationAccessDenied;
        private set => this.RaiseAndSetIfChanged(ref _isLocationAccessDenied, value);
    }

    public bool IsScanning
    {
        get => _isScanning;
        set => this.RaiseAndSetIfChanged(ref _isScanning, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public double ScanProgress
    {
        get => _scanProgress;
        set => this.RaiseAndSetIfChanged(ref _scanProgress, value);
    }

    public string ScanMode
    {
        get => _scanMode;
        set => this.RaiseAndSetIfChanged(ref _scanMode, value);
    }

    /// <summary>Log in as "anonymous" to each FTP server found. Off by default: it is a login attempt.</summary>
    public bool TryAnonymousLogin
    {
        get => _tryAnonymousLogin;
        set => this.RaiseAndSetIfChanged(ref _tryAnonymousLogin, value);
    }

    public WifiNetwork? SelectedNetwork
    {
        get => _selectedNetwork;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedNetwork, value);
            UpdateSelectedNetworkStatus();
        }
    }

    public FtpServerInfo? SelectedFtpServer
    {
        get => _selectedFtpServer;
        set => this.RaiseAndSetIfChanged(ref _selectedFtpServer, value);
    }

    public int FoundNetworksCount
    {
        get => _foundNetworksCount;
        set => this.RaiseAndSetIfChanged(ref _foundNetworksCount, value);
    }

    public int ScannedHostsCount
    {
        get => _scannedHostsCount;
        set => this.RaiseAndSetIfChanged(ref _scannedHostsCount, value);
    }

    /// <summary>Hosts in the subnet the FTP scan probes; 0 until it starts.</summary>
    public int TotalHostsCount
    {
        get => _totalHostsCount;
        set => this.RaiseAndSetIfChanged(ref _totalHostsCount, value);
    }

    public int FoundFtpServersCount
    {
        get => _foundFtpServersCount;
        set => this.RaiseAndSetIfChanged(ref _foundFtpServersCount, value);
    }

    public ObservableCollection<WifiNetwork> Networks => _networks;
    public ObservableCollection<WifiNetwork> ConnectedNetworks => _connectedNetworks;
    public ObservableCollection<FtpServerInfo> FtpServers => _ftpServers;

    private async Task StartScanAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed) return;

        try
        {
            IsScanning = true;
            IsLocationAccessDenied = false;
            StatusMessage = _localizer.GetString("ScanStarting");

            ClearCollections();

            _cts?.Dispose();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            // No ConfigureAwait(false) in a view model: the continuations update bound properties on the UI thread.
            await _wifiScanner.ScanNetworksAsync(new ScanOptions(TryAnonymousLogin), _cts.Token);

            if (_cts is { Token.IsCancellationRequested: false })
            {
                StatusMessage = FormatSummary("ScanComplete");
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = _localizer.GetString("ScanCancelled");
        }
        catch (WifiUnavailableException ex) when (ex.Reason == WifiUnavailableReason.LocationAccessDenied)
        {
            // Not "no Wi-Fi": the adapter works, Windows only needs location access to be allowed.
            IsLocationAccessDenied = true;
            StatusMessage = _localizer.GetString("WifiLocationAccessDenied");
            StaticFileLogger.LogWarning("WiFi scan denied: location access is off");
        }
        catch (WifiUnavailableException ex)
        {
            StatusMessage = _localizer.GetString("WifiUnavailable");
            StaticFileLogger.LogWarning($"WiFi scan unavailable: {ex.InnerException?.Message ?? ex.Message}");
        }
        catch (Exception ex)
        {
            StatusMessage = _localizer.Format("ScanFailed", ex.Message);
            StaticFileLogger.LogError($"WiFi scan error: {ex}");
        }
        finally
        {
            IsScanning = false;
            ScanProgress = 0;
        }
    }

    private void ClearCollections()
    {
        Networks.Clear();
        ConnectedNetworks.Clear();
        FtpServers.Clear();
        FoundNetworksCount = 0;
        ScannedHostsCount = 0;
        TotalHostsCount = 0;
        ScanProgress = 0;
        FoundFtpServersCount = 0;
    }

    // "ScanComplete" / "ScanStopped": networks, open networks, FTP servers, networks that need a connection.
    private string FormatSummary(string key) => _localizer.Format(key,
        Networks.Count,
        Networks.Count(n => n.SecurityType == "IEEE80211_Open"),
        FtpServers.Count,
        Networks.Count(n => n.ScanStatus == FtpScanStatus.RequiresConnection));

    private void StopScan()
    {
        if (_disposed) return;

        _cts?.Cancel();
        _wifiScanner.StopScan();
        IsScanning = false;
        StatusMessage = FormatSummary("ScanStopped");
    }

    private string DescribeAnonymous(bool? allowed) => _localizer.GetString(allowed switch
    {
        true => "AnonymousAllowed",
        false => "AnonymousRefused",
        null => "AnonymousNotChecked",
    });

    private void ConnectToFtpServer()
    {
        if (SelectedFtpServer == null) return;

        StaticFileLogger.LogInformation(
            $"FTP server selected: {SelectedFtpServer.IpAddress}:{SelectedFtpServer.Port}");

        StatusMessage = _localizer.Format("FtpServerSelected",
            SelectedFtpServer.IpAddress,
            SelectedFtpServer.Port,
            SelectedFtpServer.ServerType,
            DescribeAnonymous(SelectedFtpServer.IsAnonymousAllowed),
            _localizer.GetString(SelectedFtpServer.SupportsSSL ? "TlsSupported" : "TlsNotSupported"),
            Math.Round(SelectedFtpServer.ResponseTime.TotalMilliseconds));
    }

    private void UpdateSelectedNetworkStatus()
    {
        if (SelectedNetwork == null) return;

        var statusInfo = SelectedNetwork.ScanStatus switch
        {
            FtpScanStatus.Found => _localizer.Format("ScanStatusFound", SelectedNetwork.FtpServerAddress),
            FtpScanStatus.NotFound => _localizer.GetString("ScanStatusNotFound"),
            FtpScanStatus.Scanning => _localizer.GetString("ScanStatusScanning"),
            FtpScanStatus.RequiresConnection => _localizer.GetString("ScanStatusRequiresConnection"),
            FtpScanStatus.Error => _localizer.GetString("ScanStatusError"),
            _ => _localizer.GetString("ScanStatusNotScanned"),
        };

        StatusMessage = _localizer.Format("NetworkStatus",
            SelectedNetwork.SSID, SelectedNetwork.SignalStrength, SelectedNetwork.SecurityType, statusInfo);
    }

    private async Task ExportResultsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var generatedAt = _timeProvider.GetLocalNow().DateTime;
            var filename = $"wifi_hybrid_scan_{generatedAt.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.txt";
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), filename);

            // Snapshot on the UI thread: the scan keeps adding to the live collections while the file is written.
            await ScanResultsExporter.WriteAsync(path, [.. Networks], [.. FtpServers], generatedAt, cancellationToken);

            StatusMessage = _localizer.Format("ScanExported", filename);
            StaticFileLogger.LogInformation($"Scan results exported to {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = _localizer.Format("ScanExportFailed", ex.Message);
            StaticFileLogger.LogError($"Export error: {ex.Message}");
        }
    }

    private void ClearResults()
    {
        if (_disposed) return;

        ClearCollections();

        _wifiScanner.ClearScanCache();

        StatusMessage = _localizer.GetString("ScanCleared");
    }

    private void RefreshNetworkList()
    {
        this.RaisePropertyChanged(nameof(Networks));
        this.RaisePropertyChanged(nameof(ConnectedNetworks));
        this.RaisePropertyChanged(nameof(FtpServers));
    }

    private void OnNetworkFound(NetworkFoundEventArgs e)
    {
        var existing = Networks.FirstOrDefault(n => n.BSSID == e.Network.BSSID);
        if (existing != null)
        {
            var index = Networks.IndexOf(existing);
            Networks[index] = e.Network;
        }
        else
        {
            Networks.Add(e.Network);
            FoundNetworksCount = Networks.Count;
        }

        UpdateScanningStatus(e.Network);
    }

    private void UpdateScanningStatus(WifiNetwork network)
    {
        if (network.IsConnected)
        {
            StatusMessage = _localizer.Format("ScanningYourNetwork", network.SSID, network.IpAddress);
        }
        else if (network.SecurityType == "IEEE80211_Open" &&
                 network.ScanStatus == FtpScanStatus.RequiresConnection)
        {
            StatusMessage = _localizer.Format("OpenNetworkFound", network.SSID);
        }
    }

    private void OnNetworkConnected(NetworkConnectedEventArgs e)
    {
        var existing = ConnectedNetworks.FirstOrDefault(n => n.BSSID == e.Network.BSSID);
        if (existing == null)
        {
            ConnectedNetworks.Add(e.Network);
        }
        else
        {
            var index = ConnectedNetworks.IndexOf(existing);
            ConnectedNetworks[index] = e.Network;
        }
    }

    // The old code counted found servers here and divided by a fixed 254, whatever the subnet size.
    private void OnFtpScanProgress(FtpScanProgressEventArgs e)
    {
        ScannedHostsCount = e.ScannedHosts;
        TotalHostsCount = e.TotalHosts;
        ScanProgress = e.TotalHosts > 0 ? 100.0 * e.ScannedHosts / e.TotalHosts : 0;
    }

    private void OnFtpServerFound(FtpServerFoundEventArgs e)
    {
        var existing = FtpServers.FirstOrDefault(s =>
            s.IpAddress == e.ServerInfo.IpAddress && s.Port == e.ServerInfo.Port);

        if (existing != null) return;

        FtpServers.Add(e.ServerInfo);
        FoundFtpServersCount = FtpServers.Count;

        StatusMessage = _localizer.Format("FtpServerFoundStatus",
            e.ServerInfo.IpAddress,
            e.ServerInfo.Port,
            e.ServerInfo.ServerType,
            DescribeAnonymous(e.ServerInfo.IsAnonymousAllowed),
            Math.Round(e.ServerInfo.ResponseTime.TotalMilliseconds));
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private void Dispose(bool disposing)
    {
        if (_disposed) return;

        if (disposing)
        {
            _subscriptions.Dispose();

            StopScan();

            _cts?.Dispose();
            _cts = null;

            StartScanCommand.Dispose();
            StopScanCommand.Dispose();
            ConnectToFtpServerCommand.Dispose();
            ExportResultsCommand.Dispose();
            ClearResultsCommand.Dispose();
            RefreshNetworkListCommand.Dispose();
            OpenLocationSettingsCommand.Dispose();
        }

        _disposed = true;
    }
}
