using System.ComponentModel;
using System.Globalization;
using System.Reactive.Linq;
using NativeWifi;
using WhisperFTPApp.Assets;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class ScanWindowViewModelTests
{
    [Fact]
    public async Task StartScanCommand_WhenWifiIsUnavailable_ShowsLocalizedMessageAndStopsScanning()
    {
        // Arrange: the real scanner on a machine whose WLAN AutoConfig service is stopped
        using var scanner = new WifiScannerService(static WlanClient () => throw new Win32Exception(1062));
        using var viewModel = new ScanWindowViewModel(scanner);

        // Act
        await viewModel.StartScanCommand.Execute();

        // Assert
        Assert.Equal(Resources.ResourceManager.GetString("WifiUnavailable", CultureInfo.InvariantCulture), viewModel.StatusMessage);
        Assert.False(viewModel.IsScanning);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ru-RU")]
    public void WifiUnavailable_IsTranslatedForEverySupportedLanguage(string cultureName)
    {
        // Act
        var text = Resources.ResourceManager.GetString("WifiUnavailable", new CultureInfo(cultureName));

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains("Wi-Fi", text, StringComparison.Ordinal);
    }

    [Fact]
    public void WifiUnavailable_RussianTextDiffersFromEnglish()
    {
        // Act
        var english = Resources.ResourceManager.GetString("WifiUnavailable", new CultureInfo("en"));
        var russian = Resources.ResourceManager.GetString("WifiUnavailable", new CultureInfo("ru-RU"));

        // Assert: a missing ru-RU entry would silently fall back to the English text
        Assert.NotEqual(english, russian);
    }
}
