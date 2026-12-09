using WhisperFTPApp.Configurations;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

/// <summary>Overlapping refreshes of the remote list, with listings answered in an order chosen by the test.</summary>
public sealed class RemoteFileViewModelRefreshTests : IDisposable
{
    private readonly FakeFtpService _ftpService = new();
    private readonly StatusService _status = new();
    private readonly RemoteFileViewModel _viewModel;

    public RemoteFileViewModelRefreshTests()
    {
        _viewModel = new RemoteFileViewModel(_ftpService, () => new FtpConfiguration
        {
            FtpAddress = "127.0.0.1",
            Username = "user",
            Password = "secret",
        }, _status, new LocalizationService());
    }

    private static TimeSpan Timeout => TimeSpan.FromSeconds(5);

    public void Dispose()
    {
        _viewModel.Dispose();
        _status.Dispose();
    }

    [Fact]
    public async Task RefreshDirectoryAsync_WhenAnOlderListingAnswersLast_ShowsOnlyTheNewerFolder()
    {
        // Arrange: start listing /old, then navigate to /new before /old answers
        _viewModel.CurrentDirectory = "/old";
        var older = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);
        _viewModel.CurrentDirectory = "/new";
        var newer = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);

        // Act
        _ftpService.CompleteListing("/new", "new.txt");
        await newer.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        _ftpService.CompleteListing("/old", "old-1.txt", "old-2.txt");
        await older.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        // Assert: both used to Clear() and Add() into the same list
        Assert.Equal(["new.txt"], _viewModel.FtpItems.Select(i => i.Name));
        Assert.False(_viewModel.IsTransferring);
    }

    [Fact]
    public async Task RefreshDirectoryAsync_ClearsTheSelectionOfThePreviousListing()
    {
        // Arrange
        _viewModel.CurrentDirectory = "/pub";
        var first = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);
        _ftpService.CompleteListing("/pub", "a.txt");
        await first.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        var selected = _viewModel.FtpItems.Single();
        _viewModel.SelectedFtpItem = selected;
        _viewModel.SelectedFtpItems.Add(selected);
        _viewModel.CurrentDirectory = "/other";

        // Act
        var second = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);
        _ftpService.CompleteListing("/other", "b.txt");
        await second.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        // Assert: Download or Delete would otherwise act on items that are no longer shown
        Assert.Null(_viewModel.SelectedFtpItem);
        Assert.Empty(_viewModel.SelectedFtpItems);
    }

    [Fact]
    public async Task RefreshDirectoryAsync_CountsOnlyFilesInTheStatistics()
    {
        // Arrange
        _viewModel.CurrentDirectory = "/pub";
        var refresh = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);

        // Act
        _ftpService.SetListing("/pub", FakeFtpService.Folder("/pub", "photos"), FakeFtpService.File("/pub", "a.txt", 5));
        await refresh.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        // Assert: "Files:" under the remote list used to include folders, unlike the local list
        Assert.Equal(1, _viewModel.RemoteFileStats.TotalItems);
        Assert.Equal(5, _viewModel.RemoteFileStats.TotalSize);
    }

    [Fact]
    public async Task RefreshDirectoryAsync_TwiceForTheSameFolder_DoesNotDuplicateItems()
    {
        // Arrange
        _viewModel.CurrentDirectory = "/pub";
        var first = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);
        var second = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);

        // Act
        _ftpService.CompleteListing("/pub", "a.txt", "b.txt");
        await Task.WhenAll(first, second).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["a.txt", "b.txt"], _viewModel.FtpItems.Select(i => i.Name));
    }

    [Fact]
    public async Task RefreshDirectoryAsync_WhileAnOlderRefreshIsPending_StaysBusyUntilTheNewestFinishes()
    {
        // Arrange
        _viewModel.CurrentDirectory = "/old";
        var older = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);
        _viewModel.CurrentDirectory = "/new";
        var newer = _viewModel.RefreshDirectoryAsync(TestContext.Current.CancellationToken);

        // Act: the superseded refresh ends first
        await older.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        // Assert: it must not clear the busy flag of the refresh still running
        Assert.True(_viewModel.IsTransferring);
        _ftpService.CompleteListing("/new", "new.txt");
        await newer.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.False(_viewModel.IsTransferring);
    }
}
