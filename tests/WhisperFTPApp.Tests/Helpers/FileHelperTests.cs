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

}
