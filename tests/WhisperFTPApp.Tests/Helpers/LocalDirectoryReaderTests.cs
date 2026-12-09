using WhisperFTPApp.Helpers;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class LocalDirectoryReaderTests : IDisposable
{
    private readonly TempDirectory _directory = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Read_ReturnsParentThenFoldersThenFilesWithSizes()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_directory.Path, "photos"));
        File.WriteAllText(Path.Combine(_directory.Path, "notes.txt"), "12345");

        // Act
        var items = LocalDirectoryReader.Read(_directory.Path, CancellationToken);

        // Assert
        Assert.Equal(["..", "photos", "notes.txt"], items.Select(i => i.Name));
        Assert.True(items[0].IsDirectory);
        Assert.True(items[1].IsDirectory);
        Assert.False(items[2].IsDirectory);
        Assert.Equal(5, items[2].Size);
        Assert.Equal(".txt", items[2].Type);
    }

    [Fact]
    public void Read_IncludesHiddenFiles()
    {
        // Arrange
        var hidden = Path.Combine(_directory.Path, "hidden.dat");
        File.WriteAllText(hidden, "x");
        File.SetAttributes(hidden, FileAttributes.Hidden);

        // Act
        var items = LocalDirectoryReader.Read(_directory.Path, CancellationToken);

        // Assert: the old Directory.GetFiles listing showed hidden files too
        Assert.Contains(items, i => i.Name == "hidden.dat");
    }

    [Fact]
    public void Read_OfADriveRoot_HasNoParentEntry()
    {
        // Arrange
        var root = Path.GetPathRoot(_directory.Path)!;

        // Act
        var items = LocalDirectoryReader.Read(root, CancellationToken);

        // Assert
        Assert.DoesNotContain(items, i => i.Name == "..");
    }

    [Fact]
    public void Read_OfAMissingFolder_ThrowsIOException()
    {
        // Act
        var exception = Record.Exception(
            () => LocalDirectoryReader.Read(Path.Combine(_directory.Path, "missing"), CancellationToken));

        // Assert
        Assert.IsType<IOException>(exception, exactMatch: false);
    }

    [Fact]
    public void Read_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_directory.Path, "a.txt"), "x");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        var exception = Record.Exception(() => LocalDirectoryReader.Read(_directory.Path, cancellation.Token));

        // Assert
        Assert.IsType<OperationCanceledException>(exception, exactMatch: false);
    }
}
