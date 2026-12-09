using System.ComponentModel;
using NativeWifi;
using WhisperFTPApp.Enums;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class WifiScannerServiceTests
{
    // ERROR_SERVICE_NOT_ACTIVE: what WlanOpenHandle returns when the WLAN AutoConfig service is stopped.
    private const int ErrorServiceNotActive = 1062;

    public static TheoryData<Exception> WlanUnavailableErrors =>
    [
        new Win32Exception(ErrorServiceNotActive),
        new DllNotFoundException("Unable to load DLL 'wlanapi.dll'"),
    ];

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public void Constructor_DoesNotTouchTheWlanApi()
    {
        // Arrange
        var factoryCalls = 0;

        // Act
        using var service = new WifiScannerService(() =>
        {
            factoryCalls++;
            throw new Win32Exception(ErrorServiceNotActive);
        }, TimeProvider.System);

        // Assert
        Assert.Equal(0, factoryCalls);
    }

    [Fact]
    public async Task ScanNetworksAsync_WhenWindowsDeniesAccess_ReportsThatLocationAccessIsOff()
    {
        // Arrange: Windows 11 24H2+ with location access off refuses the WLAN API with ERROR_ACCESS_DENIED
        using var service = new WifiScannerService(static WlanClient () => throw new Win32Exception(5),
            TimeProvider.System);

        // Act
        var exception = await Assert.ThrowsAsync<WifiUnavailableException>(
            () => service.ScanNetworksAsync(new ScanOptions(TryAnonymousLogin: false), CancellationToken));

        // Assert: this used to read "no Wi-Fi on this computer" although the adapter works
        Assert.Equal(WifiUnavailableReason.LocationAccessDenied, exception.Reason);
    }

    [Theory]
    [MemberData(nameof(WlanUnavailableErrors))]
    public async Task ScanNetworksAsync_WhenWlanIsUnavailable_ThrowsWifiUnavailableException(Exception wlanError)
    {
        // Arrange
        using var service = new WifiScannerService(() => throw wlanError, TimeProvider.System);

        // Act
        var exception = await Assert.ThrowsAsync<WifiUnavailableException>(
            () => service.ScanNetworksAsync(new ScanOptions(TryAnonymousLogin: false), CancellationToken));

        // Assert
        Assert.Same(wlanError, exception.InnerException);
        Assert.Equal(WifiUnavailableReason.NoWifi, exception.Reason);
    }

}
