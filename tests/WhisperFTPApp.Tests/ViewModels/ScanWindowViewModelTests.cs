using System.ComponentModel;
using System.Globalization;
using System.Collections.Specialized;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using NativeWifi;
using WhisperFTPApp.Assets;
using WhisperFTPApp.Enums;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class ScanWindowViewModelTests
{
    [Fact]
    public async Task StartScanCommand_WhenWifiIsUnavailable_ShowsLocalizedMessageAndStopsScanning()
    {
        // Arrange: the real scanner on a machine whose WLAN AutoConfig service is stopped
        using var scanner = new WifiScannerService(static WlanClient () => throw new Win32Exception(1062), TimeProvider.System);
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System,
            new FakeShellLauncher());

        // Act
        await viewModel.StartScanCommand.Execute();

        // Assert
        Assert.Equal(Resources.ResourceManager.GetString("WifiUnavailable", CultureInfo.InvariantCulture), viewModel.StatusMessage);
        Assert.False(viewModel.IsScanning);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ru-RU")]
    public void WifiUnavailable_IsTranslatedForEverySupportedLanguage(string cultureName)
    {
        // Act
        var text = Resources.ResourceManager.GetString("WifiUnavailable", new CultureInfo(cultureName));

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains("Wi-Fi", text, StringComparison.Ordinal);
    }

    [Fact]
    public void WifiUnavailable_RussianTextDiffersFromEnglish()
    {
        // Act
        var english = Resources.ResourceManager.GetString("WifiUnavailable", new CultureInfo("en"));
        var russian = Resources.ResourceManager.GetString("WifiUnavailable", new CultureInfo("ru-RU"));

        // Assert: a missing ru-RU entry would silently fall back to the English text
        Assert.NotEqual(english, russian);
    }

    [Fact]
    public async Task ScannerEvents_RaisedOnABackgroundThread_UpdateTheCollectionsOnTheUiThread()
    {
        // Arrange: a dedicated thread plays the UI thread
        using var uiScheduler = new EventLoopScheduler();
        var uiThreadId = await RunOnAsync(uiScheduler, () => Environment.CurrentManagedThreadId);
        var scanner = new FakeWifiScanner();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, new FakeShellLauncher(), uiScheduler);
        var changedOnThread = new TaskCompletionSource<int>();
        viewModel.Networks.CollectionChanged += (_, _) => changedOnThread.TrySetResult(Environment.CurrentManagedThreadId);

        // Act: the real scanner raises its events from thread-pool threads
        var raisedOnThread = await Task.Run(() =>
        {
            scanner.RaiseNetworkFound(FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55"));
            return Environment.CurrentManagedThreadId;
        }, TestContext.Current.CancellationToken);

        // Assert
        var collectionThreadId = await changedOnThread.Task.WaitAsync(TimeSpan.FromSeconds(5),
            TestContext.Current.CancellationToken);
        Assert.Equal(uiThreadId, collectionThreadId);
        Assert.NotEqual(raisedOnThread, collectionThreadId);
    }

    [Fact]
    public void ScannerEvents_UpdateNetworksServersAndCounters()
    {
        // Arrange: synchronous handlers. The background-thread test above covers threading; an event loop here
        // made the assertions race the handlers when the whole suite ran in parallel.
        var scanner = new FakeWifiScanner();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, new FakeShellLauncher(),
            ImmediateScheduler.Instance);
        var network = FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55");

        // Act
        scanner.RaiseNetworkFound(network);
        scanner.RaiseNetworkFound(network); // the same BSSID again replaces, never duplicates
        scanner.RaiseNetworkConnected(network);
        scanner.RaiseFtpServerFound(network, new FtpServerInfo { IpAddress = "192.168.1.10", Port = 21 });

        // Assert
        Assert.Single(viewModel.Networks);
        Assert.Single(viewModel.ConnectedNetworks);
        Assert.Equal("192.168.1.10", Assert.Single(viewModel.FtpServers).IpAddress);
        Assert.Equal(1, viewModel.FoundNetworksCount);
        Assert.Equal(1, viewModel.FoundFtpServersCount);
    }

    [Fact]
    public async Task Dispose_UnsubscribesFromTheScanner()
    {
        // Arrange
        using var uiScheduler = new EventLoopScheduler();
        var scanner = new FakeWifiScanner();
        var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, new FakeShellLauncher(), uiScheduler);

        // Act
        viewModel.Dispose();
        scanner.RaiseNetworkFound(FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55"));
        await RunOnAsync(uiScheduler, () => 0);

        // Assert: the singleton scanner no longer keeps the view model alive
        Assert.Equal(0, scanner.SubscriberCount);
        Assert.Empty(viewModel.Networks);
    }

    private static Task<T> RunOnAsync<T>(IScheduler scheduler, Func<T> action)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        scheduler.Schedule(() => completion.SetResult(action()));
        return completion.Task;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartScanCommand_PassesTheAnonymousLoginOptionToTheScanner(bool tryAnonymousLogin)
    {
        // Arrange
        var scanner = new FakeWifiScanner();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System,
            new FakeShellLauncher())
        {
            TryAnonymousLogin = tryAnonymousLogin,
        };

        // Act
        await viewModel.StartScanCommand.Execute();

        // Assert: off unless the user turns it on
        Assert.Equal(new ScanOptions(tryAnonymousLogin), scanner.LastOptions);
    }

    [Fact]
    public void TryAnonymousLogin_IsOffByDefault()
    {
        // Act
        using var viewModel = new ScanWindowViewModel(new FakeWifiScanner(), new LocalizationService(), TimeProvider.System,
            new FakeShellLauncher());

        // Assert
        Assert.False(viewModel.TryAnonymousLogin);
    }

    [Fact]
    public void FtpScanProgress_ShowsHostsScannedOutOfTheSubnet()
    {
        // Arrange
        var scanner = new FakeWifiScanner();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, new FakeShellLauncher(),
            ImmediateScheduler.Instance);

        // Act: a /23 has 509 other hosts
        scanner.RaiseFtpScanProgress(FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55"), 120, 509);

        // Assert
        Assert.Equal(120, viewModel.ScannedHostsCount);
        Assert.Equal(509, viewModel.TotalHostsCount);
        Assert.Equal(100.0 * 120 / 509, viewModel.ScanProgress, precision: 6);
    }

    [Fact]
    public void FtpServerFound_DoesNotCountAsAScannedHost()
    {
        // Arrange
        var scanner = new FakeWifiScanner();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, new FakeShellLauncher(),
            ImmediateScheduler.Instance);
        var network = FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55");

        // Act: the old code bumped the host counter (and the progress, out of a fixed 254) per server found
        scanner.RaiseFtpServerFound(network, new FtpServerInfo { IpAddress = "192.168.1.10" });

        // Assert
        Assert.Equal(1, viewModel.FoundFtpServersCount);
        Assert.Equal(0, viewModel.ScannedHostsCount);
        Assert.Equal(0, viewModel.ScanProgress);
    }

    [Fact]
    public async Task ClearResultsCommand_ResetsTheProgress()
    {
        // Arrange
        var scanner = new FakeWifiScanner();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, new FakeShellLauncher(),
            ImmediateScheduler.Instance);
        scanner.RaiseFtpScanProgress(FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55"), 253, 253);

        // Act
        await viewModel.ClearResultsCommand.Execute();

        // Assert
        Assert.Equal(0, viewModel.ScannedHostsCount);
        Assert.Equal(0, viewModel.TotalHostsCount);
        Assert.Equal(0, viewModel.ScanProgress);
    }

    [Fact]
    public async Task StartScanCommand_WhenWindowsDeniesWifiAccess_ExplainsLocationAccessAndOffersSettings()
    {
        // Arrange
        var scanner = new FakeWifiScanner
        {
            ScanError = new WifiUnavailableException("denied", new Win32Exception(5),
                WifiUnavailableReason.LocationAccessDenied),
        };
        var shell = new FakeShellLauncher();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, shell,
            ImmediateScheduler.Instance);

        // Act
        await viewModel.StartScanCommand.Execute();
        await viewModel.OpenLocationSettingsCommand.Execute();

        // Assert: not "no Wi-Fi", and one click takes the user to the setting
        Assert.True(viewModel.IsLocationAccessDenied);
        Assert.Equal(Resources.ResourceManager.GetString("WifiLocationAccessDenied", CultureInfo.InvariantCulture),
            viewModel.StatusMessage);
        Assert.Equal(["ms-settings:privacy-location"], shell.Opened);
    }

    [Fact]
    public async Task StartScanCommand_WithoutAWifiAdapter_DoesNotOfferLocationSettings()
    {
        // Arrange
        var scanner = new FakeWifiScanner { ScanError = new WifiUnavailableException() };
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System,
            new FakeShellLauncher(), ImmediateScheduler.Instance);

        // Act
        await viewModel.StartScanCommand.Execute();

        // Assert
        Assert.False(viewModel.IsLocationAccessDenied);
        Assert.Equal(Resources.ResourceManager.GetString("WifiUnavailable", CultureInfo.InvariantCulture),
            viewModel.StatusMessage);
    }
}
