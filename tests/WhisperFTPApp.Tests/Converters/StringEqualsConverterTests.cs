using System.Globalization;
using WhisperFTPApp.Converters;

namespace WhisperFTPApp.Tests.Converters;

public sealed class StringEqualsConverterTests
{
    [Theory]
    [InlineData("en", "en", true)]
    [InlineData("en", "ru-RU", false)]
    [InlineData("EN", "en", false)]
    public void Convert_ComparesValueWithParameterOrdinally(string value, string parameter, bool expected)
    {
        // Act
        var result = StringEqualsConverter.Instance.Convert(value, typeof(bool), parameter, CultureInfo.InvariantCulture);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(null, "en")]
    [InlineData("en", null)]
    public void Convert_WithNullValueOrParameter_ReturnsFalse(string? value, string? parameter)
    {
        // Act
        var result = StringEqualsConverter.Instance.Convert(value, typeof(bool), parameter, CultureInfo.InvariantCulture);

        // Assert
        Assert.Equal(false, result);
    }
}
