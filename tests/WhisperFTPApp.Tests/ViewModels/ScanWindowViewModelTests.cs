using System.ComponentModel;
using System.Globalization;
using System.Collections.Specialized;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using NativeWifi;
using WhisperFTPApp.Assets;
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
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System);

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
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, uiScheduler);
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
    public async Task ScannerEvents_UpdateNetworksServersAndCounters()
    {
        // Arrange
        using var uiScheduler = new EventLoopScheduler();
        var scanner = new FakeWifiScanner();
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, uiScheduler);
        var network = FakeWifiScanner.CreateNetwork("HomeNet", "00:11:22:33:44:55");

        // Act
        scanner.RaiseNetworkFound(network);
        scanner.RaiseNetworkFound(network); // the same BSSID again replaces, never duplicates
        scanner.RaiseNetworkConnected(network);
        scanner.RaiseFtpServerFound(network, new FtpServerInfo { IpAddress = "192.168.1.10", Port = 21 });
        await RunOnAsync(uiScheduler, () => 0); // everything queued before has been handled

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
        var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System, uiScheduler);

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
        using var viewModel = new ScanWindowViewModel(scanner, new LocalizationService(), TimeProvider.System)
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
        using var viewModel = new ScanWindowViewModel(new FakeWifiScanner(), new LocalizationService(),
            TimeProvider.System);

        // Assert
        Assert.False(viewModel.TryAnonymousLogin);
    }
}
