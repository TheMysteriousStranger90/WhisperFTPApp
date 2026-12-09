using WhisperFTPApp.Enums;
using WhisperFTPApp.Helpers;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class FtpAddressTests
{
    [Theory]
    [InlineData("ftp.example.com", "ftp.example.com", null, nameof(FtpTlsMode.FromSettings))]
    [InlineData("  ftp.example.com  ", "ftp.example.com", null, nameof(FtpTlsMode.FromSettings))]
    [InlineData("ftp.example.com:2121", "ftp.example.com", 2121, nameof(FtpTlsMode.FromSettings))]
    [InlineData("ftp://ftp.example.com", "ftp.example.com", null, nameof(FtpTlsMode.FromSettings))]
    [InlineData("FTP://ftp.example.com:21", "ftp.example.com", 21, nameof(FtpTlsMode.FromSettings))]
    [InlineData("ftps://ftp.example.com", "ftp.example.com", null, nameof(FtpTlsMode.Implicit))]
    [InlineData("ftpes://ftp.example.com", "ftp.example.com", null, nameof(FtpTlsMode.Explicit))]
    [InlineData("ftp://ftp.example.com/pub/files", "ftp.example.com", null, nameof(FtpTlsMode.FromSettings))]
    [InlineData("192.168.1.10", "192.168.1.10", null, nameof(FtpTlsMode.FromSettings))]
    [InlineData("[::1]:2121", "::1", 2121, nameof(FtpTlsMode.FromSettings))]
    public void TryParse_WithSupportedAddress_ReturnsHostPortAndTlsMode(string input, string host, int? port,
        string tlsMode)
    {
        // Act
        var parsed = FtpAddress.TryParse(input, out var address);

        // Assert
        Assert.True(parsed);
        Assert.Equal(new FtpAddress(host, port, Enum.Parse<FtpTlsMode>(tlsMode)), address);
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("sftp://example.com")]
    public void TryParse_WithAnotherProtocol_ReportsUnsupportedScheme(string input)
    {
        // Act
        var parsed = FtpAddress.TryParse(input, out _, out var unsupportedScheme);

        // Assert
        Assert.False(parsed);
        Assert.True(unsupportedScheme);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("exa mple.com")]
    [InlineData("ftp://")]
    [InlineData("ftp.example.com:99999")]
    [InlineData("user:secret@ftp.example.com")]
    public void TryParse_WithMalformedAddress_Fails(string? input)
    {
        // Act
        var parsed = FtpAddress.TryParse(input, out _, out var unsupportedScheme);

        // Assert
        Assert.False(parsed);
        Assert.False(unsupportedScheme);
    }

    [Theory]
    [InlineData("ftps://host", 21, 990)] // the port option left at its default
    [InlineData("ftps://host", 2990, 2990)] // the user chose a port
    [InlineData("ftps://host:21", 2990, 21)] // the address names one
    [InlineData("ftp://host", 21, 21)]
    [InlineData("ftpes://host", 21, 21)] // explicit TLS runs on the control port
    public void ResolvePort_PrefersTheAddressThenTheOptionWithImplicitTlsOn990(string input, int portOption,
        int expected)
    {
        // Arrange
        Assert.True(FtpAddress.TryParse(input, out var address));

        // Act
        var port = address.ResolvePort(portOption);

        // Assert
        Assert.Equal(expected, port);
    }
}
