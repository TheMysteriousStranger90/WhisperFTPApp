using System.Text;
using NativeWifi;
using WhisperFTPApp.Utils;

namespace WhisperFTPApp.Tests.Utils;

public sealed class NetworkUtilsTests
{
    [Theory]
    [InlineData(2412000u, 1)]
    [InlineData(2437000u, 6)]
    [InlineData(2472000u, 13)]
    [InlineData(2484000u, 14)]
    public void GetChannelFromFrequency_With24GHzFrequency_ReturnsChannel(uint frequencyKHz, int expectedChannel)
    {
        // Act
        var channel = NetworkUtils.GetChannelFromFrequency(frequencyKHz);

        // Assert
        Assert.Equal(expectedChannel, channel);
    }

    [Theory]
    [InlineData(5180000u, 36)]
    [InlineData(5500000u, 100)]
    [InlineData(5745000u, 149)]
    [InlineData(5825000u, 165)]
    public void GetChannelFromFrequency_With5GHzFrequency_ReturnsChannel(uint frequencyKHz, int expectedChannel)
    {
        // Act
        var channel = NetworkUtils.GetChannelFromFrequency(frequencyKHz);

        // Assert
        Assert.Equal(expectedChannel, channel);
    }

    [Fact]
    public void GetMacAddress_WithSixBytes_ReturnsLowercaseColonSeparatedString()
    {
        // Arrange
        byte[] mac = [0x00, 0x1A, 0x2B, 0x3C, 0x4D, 0x5E];

        // Act
        var text = NetworkUtils.GetMacAddress(mac);

        // Assert
        Assert.Equal("00:1a:2b:3c:4d:5e", text);
    }

    [Fact]
    public void GetStringForSSID_WithAsciiName_ReturnsOnlyTheUsedBytes()
    {
        // Arrange: the native struct always carries a 32-byte buffer; SSIDLength says how much is used
        var buffer = new byte[32];
        var nameBytes = Encoding.ASCII.GetBytes("HomeNet");
        nameBytes.CopyTo(buffer, 0);
        var ssid = new Wlan.Dot11Ssid { SSID = buffer, SSIDLength = (uint)nameBytes.Length };

        // Act
        var name = NetworkUtils.GetStringForSSID(ssid);

        // Assert
        Assert.Equal("HomeNet", name);
    }
}
