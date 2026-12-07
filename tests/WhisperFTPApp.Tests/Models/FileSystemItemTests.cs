using WhisperFTPApp.Models;

namespace WhisperFTPApp.Tests.Models;

public sealed class FileSystemItemTests
{
    [Theory]
    [InlineData(@"C:\data\docs\a.txt", @"C:\data", @"docs\a.txt")]
    [InlineData("/pub/files/a.txt", "/pub", "files/a.txt")]
    [InlineData("/pub/a.txt", "/pub/", "a.txt")]
    public void GetRelativePath_WithBasePathPrefix_ReturnsRemainder(string fullPath, string basePath, string expected)
    {
        // Arrange
        var item = new FileSystemItem { FullPath = fullPath };

        // Act
        var relative = item.GetRelativePath(basePath);

        // Assert
        Assert.Equal(expected, relative);
    }

    [Fact]
    public void AddChild_SetsParentAndAddsToChildren()
    {
        // Arrange
        var parent = new FileSystemItem { Name = "pub", IsDirectory = true };
        var child = new FileSystemItem { Name = "a.txt" };

        // Act
        parent.AddChild(child);

        // Assert
        Assert.Same(parent, child.Parent);
        Assert.Contains(child, parent.Children);
    }

    [Fact]
    public void RemoveChild_ClearsParentAndRemovesFromChildren()
    {
        // Arrange
        var parent = new FileSystemItem { Name = "pub", IsDirectory = true };
        var child = new FileSystemItem { Name = "a.txt" };
        parent.AddChild(child);

        // Act
        parent.RemoveChild(child);

        // Assert
        Assert.Null(child.Parent);
        Assert.Empty(parent.Children);
    }

    [Fact]
    public void GetPathToRoot_ReturnsItemsFromRootToSelf()
    {
        // Arrange
        var root = new FileSystemItem { Name = "/" };
        var folder = new FileSystemItem { Name = "pub" };
        var file = new FileSystemItem { Name = "a.txt" };
        root.AddChild(folder);
        folder.AddChild(file);

        // Act
        var path = file.GetPathToRoot();

        // Assert
        Assert.Equal([root, folder, file], path);
        Assert.Same(root, file.Root);
    }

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
