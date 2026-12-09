using System.Globalization;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class LocalizationServiceTests
{
    private static readonly LocalizationService English = new(new CultureInfo("en"));
    private static readonly LocalizationService Russian = new(new CultureInfo("ru-RU"));

    [Fact]
    public void GetString_ReturnsTheTextOfTheCurrentLanguage()
    {
        // Act & Assert
        Assert.Equal("Connected successfully", English.GetString("StatusConnected"));
        Assert.Equal("Подключено", Russian.GetString("StatusConnected"));
    }

    [Fact]
    public void GetString_ForAnUnknownKey_ReturnsTheKey()
    {
        // Act
        var text = Russian.GetString("NoSuchKey");

        // Assert: a missing string shows up as its key instead of an empty label
        Assert.Equal("NoSuchKey", text);
    }

    [Fact]
    public void Format_FillsThePlaceholdersOfTheTranslatedText()
    {
        // Act
        var text = Russian.Format("StatusLocalLoaded", 12, @"C:\Temp");

        // Assert
        Assert.Equal(@"Загружено элементов: 12 из C:\Temp", text);
    }
}
