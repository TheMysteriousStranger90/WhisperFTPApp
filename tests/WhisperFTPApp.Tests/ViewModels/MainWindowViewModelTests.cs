using System.Reactive.Linq;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class MainWindowViewModelTests : IAsyncLifetime
{
    private readonly StatusService _status = new();
    private readonly LocalizationService _localizer = new();
    private TestDatabase _database = null!;
    private SettingsService _settings = null!;
    private BackgroundService _background = null!;
    private ConnectionViewModel _connection = null!;
    private LocalFileViewModel _localFiles = null!;
    private FileManagerViewModel _fileManager = null!;
    private ScanWindowViewModel _scan = null!;
    private SettingsWindowViewModel _settingsPage = null!;
    private MainWindowViewModel _viewModel = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(CancellationToken);
        _settings = new SettingsService(_database.ContextFactory, new CredentialEncryptionService(),
            _database.PathManager);
        _background = new BackgroundService(_settings);
        var ftp = new FakeFtpService();
        _connection = new ConnectionViewModel(ftp, _settings,
            new CertificateTrustStore(_database.ContextFactory, TimeProvider.System), TimeProvider.System, _status, _localizer);
        _localFiles = new LocalFileViewModel(_status, _localizer);
        _fileManager = new FileManagerViewModel(ftp, _connection, _localFiles, _status, _localizer);
        _scan = new ScanWindowViewModel(new FakeWifiScanner(), _localizer, TimeProvider.System, new FakeShellLauncher());
        _settingsPage = new SettingsWindowViewModel(_settings, _background, _localizer, _status);
        _viewModel = new MainWindowViewModel(_fileManager, _scan, _settingsPage, _background, _status, _localizer);
    }

    public ValueTask DisposeAsync()
    {
        _viewModel.Dispose();
        _settingsPage.Dispose();
        _scan.Dispose();
        _fileManager.Dispose();
        _connection.Dispose();
        _localFiles.Dispose();
        _background.Dispose();
        _settings.Dispose();
        _database.Dispose();
        _status.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public void CurrentPage_AtStart_IsTheFileManager()
    {
        // Assert
        Assert.Same(_fileManager, _viewModel.CurrentPage);
    }

    [Fact]
    public async Task ShowCommands_SwitchBetweenThePageViewModels()
    {
        // Act & Assert
        await _viewModel.ShowScanViewCommand.Execute();
        Assert.Same(_scan, _viewModel.CurrentPage);

        await _viewModel.ShowSettingsCommand.Execute();
        Assert.Same(_settingsPage, _viewModel.CurrentPage);

        await _viewModel.ShowMainViewCommand.Execute();
        Assert.Same(_fileManager, _viewModel.CurrentPage);
    }

    [Fact]
    public void ViewLocator_KnowsAViewForEveryPage()
    {
        // Arrange
        var locator = new ViewLocator();

        // Act & Assert: the old locator built views by name through reflection and matched every ReactiveObject
        Assert.All([_fileManager, _scan, (object)_settingsPage], page => Assert.True(locator.Match(page)));
    }

    [Fact]
    public void ViewLocator_IgnoresViewModelsThatAreNotPages()
    {
        // Arrange
        var locator = new ViewLocator();

        // Act & Assert: a FileSystemItem is a ReactiveObject too and used to become "Not Found" text
        Assert.False(locator.Match(new FileSystemItem()));
        Assert.False(locator.Match(_viewModel));
        Assert.False(locator.Match(null));
    }
}
