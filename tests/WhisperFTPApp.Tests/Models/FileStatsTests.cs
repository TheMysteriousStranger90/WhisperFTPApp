using WhisperFTPApp.Models;

namespace WhisperFTPApp.Tests.Models;

public sealed class FileStatsTests
{
    [Fact]
    public void From_CountsOnlyFiles()
    {
        // Arrange
        FileSystemItem[] items =
        [
            new() { Name = "..", IsDirectory = true },
            new() { Name = "photos", IsDirectory = true, Size = 4096 },
            new() { Name = "a.txt", Size = 3 },
            new() { Name = "b.txt", Size = 4 },
        ];

        // Act
        var stats = FileStats.From(items, selected: null);

        // Assert: the remote pane used to count folders (and their listed size) as files
        Assert.Equal(new FileStats(2, 7, 0, 0), stats);
    }

    [Fact]
    public void From_WithASelectedFolder_CountsItWithoutASize()
    {
        // Arrange
        var folder = new FileSystemItem { Name = "photos", IsDirectory = true, Size = 4096 };

        // Act
        var stats = FileStats.From([folder], folder);

        // Assert
        Assert.Equal(1, stats.SelectedItems);
        Assert.Equal(0, stats.SelectedSize);
    }
}
