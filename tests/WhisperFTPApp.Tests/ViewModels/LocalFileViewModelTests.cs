using System.Reactive.Linq;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class LocalFileViewModelTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly LocalFileViewModel _viewModel = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _viewModel.Dispose();
        _directory.Dispose();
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
        _viewModel.StatusChanged += (_, e) => statusMessages.Add(e.Message);
        _viewModel.LocalCurrentPath = Path.Combine(_directory.Path, "missing");

        // Act
        await _viewModel.RefreshLocalFilesAsync(CancellationToken);

        // Assert
        Assert.Empty(_viewModel.LocalItems);
        Assert.Contains(statusMessages, m => m.StartsWith("Error accessing directory", StringComparison.Ordinal));
    }
}
