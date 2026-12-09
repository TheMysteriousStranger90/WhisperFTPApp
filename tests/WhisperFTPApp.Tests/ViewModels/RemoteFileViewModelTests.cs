using System.Reactive.Linq;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Models.Navigations;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

/// <summary>
/// Navigation state of <see cref="RemoteFileViewModel"/>. The FTP service is real but never connected,
/// so listing a folder reports an error and the navigation state is what is left to check.
/// </summary>
public sealed class RemoteFileViewModelTests : IAsyncLifetime
{
    private readonly StatusService _status = new();
    private TestDatabase _database = null!;
    private FtpService _ftpService = null!;
    private RemoteFileViewModel _viewModel = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(TestContext.Current.CancellationToken);
        _ftpService = new FtpService(new CertificateTrustStore(_database.ContextFactory, TimeProvider.System),
            TimeProvider.System);
        _viewModel = new RemoteFileViewModel(_ftpService, () => new FtpConfiguration
        {
            FtpAddress = "127.0.0.1",
            Username = "user",
            Password = "secret",
            EnableSsl = false,
        }, _status, new LocalizationService());
    }

    public async ValueTask DisposeAsync()
    {
        _viewModel.Dispose();
        await _ftpService.DisposeAsync();
        _status.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task NavigateToPathCommand_BuildsOneBreadcrumbPerFolder()
    {
        // Act
        await _viewModel.NavigateToPathCommand.Execute("/pub/files");

        // Assert
        Assert.Equal("/pub/files", _viewModel.CurrentDirectory);
        Assert.Equal(
            [new BreadcrumbItem("/", "Root"), new BreadcrumbItem("/pub", "pub"), new BreadcrumbItem("/pub/files", "files")],
            _viewModel.Breadcrumbs);
    }

    [Fact]
    public async Task NavigateToPathCommand_ToAShorterPath_ReplacesTheBreadcrumbs()
    {
        // Arrange
        await _viewModel.NavigateToPathCommand.Execute("/pub/files/2026");

        // Act: what clicking the "pub" crumb does
        await _viewModel.NavigateToPathCommand.Execute("/pub");

        // Assert
        Assert.Equal([new BreadcrumbItem("/", "Root"), new BreadcrumbItem("/pub", "pub")], _viewModel.Breadcrumbs);
    }

    [Fact]
    public async Task NavigateToPathCommand_WithEmptyPath_KeepsTheCurrentFolder()
    {
        // Arrange
        await _viewModel.NavigateToPathCommand.Execute("/pub");

        // Act
        await _viewModel.NavigateToPathCommand.Execute(string.Empty);

        // Assert
        Assert.Equal("/pub", _viewModel.CurrentDirectory);
    }

    [Fact]
    public async Task NavigateToPathCommand_WhenNotConnected_ReportsTheListingError()
    {
        // Arrange
        var statusMessages = new List<string>();
        using var messages = _status.Messages.Subscribe(statusMessages.Add);

        // Act
        await _viewModel.NavigateToPathCommand.Execute("/pub");

        // Assert: the error is shown, not thrown out of the command
        Assert.Contains(statusMessages, m => m.Contains("Not connected", StringComparison.Ordinal));
    }
}
