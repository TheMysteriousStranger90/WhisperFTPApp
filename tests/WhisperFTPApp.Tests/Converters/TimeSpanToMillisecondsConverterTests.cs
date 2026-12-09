using System.Globalization;
using WhisperFTPApp.Converters;

namespace WhisperFTPApp.Tests.Converters;

public sealed class TimeSpanToMillisecondsConverterTests
{
    [Fact]
    public void Convert_WithTimeSpan_ReturnsRoundedMilliseconds()
    {
        // Arrange
        var elapsed = TimeSpan.FromMilliseconds(1234.4);

        // Act
        var result = TimeSpanToMillisecondsConverter.Instance.Convert(elapsed, typeof(string), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.Equal("1234ms", result);
    }

    [Fact]
    public void Convert_WithNonTimeSpan_ReturnsNotAvailable()
    {
        // Act
        var result = TimeSpanToMillisecondsConverter.Instance.Convert(null, typeof(string), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.Equal("N/A", result);
    }
}
