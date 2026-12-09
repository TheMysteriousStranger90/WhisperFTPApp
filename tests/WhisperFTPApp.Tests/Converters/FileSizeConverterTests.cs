using System.Globalization;
using WhisperFTPApp.Converters;

namespace WhisperFTPApp.Tests.Converters;

public sealed class FileSizeConverterTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(2048L, "2 KB")]
    [InlineData(1572864L, "1.5 MB")]
    public void Convert_WithLongSize_ReturnsFormattedSize(long size, string expected)
    {
        // Act
        var result = FileSizeConverter.Instance.Convert(size, typeof(string), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Convert_WithNull_ReturnsZeroBytes()
    {
        // Act
        var result = FileSizeConverter.Instance.Convert(null, typeof(string), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.Equal("0 B", result);
    }

    [Fact]
    public void ConvertBack_IsNotSupported()
    {
        // Act
        var exception = Record.Exception(() =>
            FileSizeConverter.Instance.ConvertBack("1 KB", typeof(long), null, CultureInfo.InvariantCulture));

        // Assert
        Assert.IsType<NotSupportedException>(exception);
    }
}
