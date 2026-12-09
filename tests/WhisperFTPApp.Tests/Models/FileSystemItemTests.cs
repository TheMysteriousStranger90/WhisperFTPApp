using WhisperFTPApp.Models;

namespace WhisperFTPApp.Tests.Models;

public sealed class FileSystemItemTests
{

    [Fact]
    public void Name_WhenChanged_RaisesPropertyChanged()
    {
        // Arrange
        var item = new FileSystemItem { Name = "old" };
        var raised = new List<string?>();
        item.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        // Act
        item.Name = "new";

        // Assert
        Assert.Equal([nameof(FileSystemItem.Name)], raised);
    }
}
