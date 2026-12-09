using WhisperFTPApp.Configurations;

namespace WhisperFTPApp.Tests.Configurations;

public sealed class FtpConfigurationTests
{
    private static readonly FtpConfiguration Configuration = new()
    {
        FtpAddress = "ftp.example.com",
        Username = "user",
        Password = "s3cret-value",
        Port = 2121,
    };

    [Fact]
    public void ToString_NeverContainsThePassword()
    {
        // Act: a record would print every property, password included, wherever it is logged
        var text = Configuration.ToString();

        // Assert
        Assert.DoesNotContain("s3cret-value", text, StringComparison.Ordinal);
        Assert.Contains("ftp.example.com", text, StringComparison.Ordinal);
    }

    [Fact]
    public void With_ChangesOnlyTheGivenSetting()
    {
        // Act
        var implicitTls = Configuration with { UseImplicitTls = true, Port = 990 };

        // Assert
        Assert.Equal(Configuration with { UseImplicitTls = true, Port = 990 }, implicitTls);
        Assert.Equal("s3cret-value", implicitTls.Password);
        Assert.False(Configuration.UseImplicitTls);
    }
}
