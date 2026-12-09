using System.Reactive.Linq;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class LocalFileViewModelTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly StatusService _status = new();
    private readonly LocalFileViewModel _viewModel;

    public LocalFileViewModelTests()
    {
        _viewModel = new LocalFileViewModel(_status, new LocalizationService());
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _viewModel.Dispose();
        _directory.Dispose();
        _status.Dispose();
    }

    [Fact]
    public async Task RefreshLocalFilesAsync_LoadsTheFolderAndUpdatesStatistics()
    {
        // Arrange
        await File.WriteAllTextAsync(Path.Combine(_directory.Path, "a.txt"), "123", CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_directory.Path, "b.txt"), "4567", CancellationToken);
        _viewModel.LocalCurrentPath = _directory.Path;

        // Act
        await _viewModel.RefreshLocalFilesAsync(CancellationToken);

        // Assert
        Assert.Equal(["..", "a.txt", "b.txt"], _viewModel.LocalItems.Select(i => i.Name));
        Assert.Equal(2, _viewModel.LocalFileStats.TotalItems);
        Assert.Equal(7, _viewModel.LocalFileStats.TotalSize);
    }

    [Fact]
    public async Task SelectedLocalItem_WhenAFolderIsSelected_StaysInTheCurrentFolder()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_directory.Path, "photos"));
        _viewModel.LocalCurrentPath = _directory.Path;
        await _viewModel.RefreshLocalFilesAsync(CancellationToken);

        // Act: a single click selects the folder (double-click opens it)
        _viewModel.SelectedLocalItem = _viewModel.LocalItems.Single(i => i.Name == "photos");

        // Assert: the old code navigated into it, so a folder could never be selected for upload
        Assert.Equal(_directory.Path, _viewModel.LocalCurrentPath);
        Assert.Equal("photos", _viewModel.SelectedLocalItem?.Name);
    }

    [Fact]
    public async Task RefreshLocalFilesAsync_ClearsTheSelectionOfThePreviousListing()
    {
        // Arrange
        await File.WriteAllTextAsync(Path.Combine(_directory.Path, "a.txt"), "1", CancellationToken);
        _viewModel.LocalCurrentPath = _directory.Path;
        await _viewModel.RefreshLocalFilesAsync(CancellationToken);
        var selected = _viewModel.LocalItems.Single(i => i.Name == "a.txt");
        _viewModel.SelectedLocalItem = selected;
        _viewModel.SelectedLocalItems.Add(selected);

        // Act
        await _viewModel.RefreshLocalFilesAsync(CancellationToken);

        // Assert: Upload would otherwise send items that are no longer in the list
        Assert.Null(_viewModel.SelectedLocalItem);
        Assert.Empty(_viewModel.SelectedLocalItems);
    }

    [Fact]
    public async Task RefreshLocalFilesAsync_WhenANewerRefreshStarts_ShowsOnlyTheNewerFolder()
    {
        // Arrange
        var older = Directory.CreateDirectory(Path.Combine(_directory.Path, "older")).FullName;
        var newer = Directory.CreateDirectory(Path.Combine(_directory.Path, "newer")).FullName;
        await File.WriteAllTextAsync(Path.Combine(older, "old.txt"), "x", CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(newer, "new.txt"), "x", CancellationToken);

        // Act: fast navigation, the first listing may finish last
        _viewModel.LocalCurrentPath = older;
        var first = _viewModel.RefreshLocalFilesAsync(CancellationToken);
        _viewModel.LocalCurrentPath = newer;
        var second = _viewModel.RefreshLocalFilesAsync(CancellationToken);
        await Task.WhenAll(first, second);

        // Assert
        Assert.Contains(_viewModel.LocalItems, i => i.Name == "new.txt");
        Assert.DoesNotContain(_viewModel.LocalItems, i => i.Name == "old.txt");
    }

    [Fact]
    public async Task NavigateLocalUpCommand_WithoutACurrentFolder_DoesNothingInsteadOfFailing()
    {
        // Arrange: no drive selected yet
        _viewModel.LocalCurrentPath = string.Empty;

        // Act: Directory.GetParent("") used to throw ArgumentException here
        var exception = await Record.ExceptionAsync(async () => await _viewModel.NavigateLocalUpCommand.Execute());

        // Assert
        Assert.Null(exception);
        Assert.Empty(_viewModel.LocalCurrentPath);
    }

    [Fact]
    public async Task RefreshLocalFilesAsync_ForAMissingFolder_ClearsTheListAndReportsTheError()
    {
        // Arrange
        var statusMessages = new List<string>();
        using var messages = _status.Messages.Subscribe(statusMessages.Add);
        _viewModel.LocalCurrentPath = Path.Combine(_directory.Path, "missing");

        // Act
        await _viewModel.RefreshLocalFilesAsync(CancellationToken);

        // Assert
        Assert.Empty(_viewModel.LocalItems);
        Assert.Contains(statusMessages, m => m.StartsWith("Error accessing directory", StringComparison.Ordinal));
    }
}
