using WhisperFTPApp.Helpers;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class FileHelperTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1023 B")]
    [InlineData(1024L, "1 KB")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(1048576L, "1 MB")]
    [InlineData(5368709120L, "5 GB")]
    public void FormatFileSize_WithNonNegativeBytes_ReturnsHumanReadableSize(long bytes, string expected)
    {
        // Act
        var text = FileHelper.FormatFileSize(bytes);

        // Assert
        Assert.Equal(expected, text);
    }

    [Fact]
    public void FormatFileSize_WithNegativeBytes_ReturnsZero()
    {
        // Act
        var text = FileHelper.FormatFileSize(-1);

        // Assert
        Assert.Equal("0 B", text);
    }

    [Theory]
    [InlineData(".jpg")]
    [InlineData(".PNG")]
    [InlineData(".webp")]
    public void IsImageFile_WithImageExtension_ReturnsTrue(string extension)
    {
        // Act
        var isImage = FileHelper.IsImageFile(extension);

        // Assert
        Assert.True(isImage);
    }

    [Theory]
    [InlineData(".txt")]
    [InlineData(".mp4")]
    [InlineData("")]
    public void IsImageFile_WithOtherExtension_ReturnsFalse(string extension)
    {
        // Act
        var isImage = FileHelper.IsImageFile(extension);

        // Assert
        Assert.False(isImage);
    }

    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("a<b>c.txt", "a_b_c.txt")]
    [InlineData("", "unnamed")]
    [InlineData("<>", "unnamed")]
    public void SanitizeFileName_RemovesInvalidCharacters(string fileName, string expected)
    {
        // Act
        var sanitized = FileHelper.SanitizeFileName(fileName);

        // Assert
        Assert.Equal(expected, sanitized);
    }

    [Fact]
    public void GetUniqueFileName_WhenFileDoesNotExist_ReturnsOriginalPath()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var path = FileHelper.GetUniqueFileName(directory.Path, "data.txt");

        // Assert
        Assert.Equal(Path.Combine(directory.Path, "data.txt"), path);
    }

    [Fact]
    public void GetUniqueFileName_WhenFilesExist_AppendsNextFreeCounter()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.WriteAllText(Path.Combine(directory.Path, "data.txt"), "existing");
        File.WriteAllText(Path.Combine(directory.Path, "data (1).txt"), "existing");

        // Act
        var path = FileHelper.GetUniqueFileName(directory.Path, "data.txt");

        // Assert
        Assert.Equal(Path.Combine(directory.Path, "data (2).txt"), path);
    }
}
