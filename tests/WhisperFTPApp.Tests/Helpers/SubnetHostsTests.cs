using System.Net;
using WhisperFTPApp.Helpers;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class SubnetHostsTests
{
    [Fact]
    public void Enumerate_ForASlash24_ReturnsEveryOtherHost()
    {
        // Act
        var hosts = SubnetHosts.Enumerate(IPAddress.Parse("192.168.1.78"), IPAddress.Parse("255.255.255.0"));

        // Assert: .1 to .254 without the network, broadcast and this computer's own address
        Assert.Equal(253, hosts.Count);
        Assert.Equal(IPAddress.Parse("192.168.1.1"), hosts[0]);
        Assert.Equal(IPAddress.Parse("192.168.1.254"), hosts[^1]);
        Assert.DoesNotContain(IPAddress.Parse("192.168.1.78"), hosts);
    }

    [Fact]
    public void Enumerate_ForASlash23_CoversBothHalves()
    {
        // Act: the old scan always took the /24 of the address and missed 10.0.4.x here
        var hosts = SubnetHosts.Enumerate(IPAddress.Parse("10.0.5.20"), IPAddress.Parse("255.255.254.0"));

        // Assert
        Assert.Equal(509, hosts.Count);
        Assert.Contains(IPAddress.Parse("10.0.4.1"), hosts);
        Assert.Contains(IPAddress.Parse("10.0.5.254"), hosts);
    }

    [Fact]
    public void Enumerate_ForASubnetLargerThanTheLimit_ScansTheSlash24AroundThisComputer()
    {
        // Act: a /16 has 65,534 hosts
        var hosts = SubnetHosts.Enumerate(IPAddress.Parse("172.16.40.9"), IPAddress.Parse("255.255.0.0"));

        // Assert
        Assert.Equal(253, hosts.Count);
        Assert.All(hosts, host => Assert.StartsWith("172.16.40.", host.ToString(), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("255.255.255.255")]
    [InlineData("255.255.255.254")]
    public void Enumerate_ForASubnetWithoutOtherHosts_ReturnsNothing(string mask)
    {
        // Act
        var hosts = SubnetHosts.Enumerate(IPAddress.Parse("10.1.1.1"), IPAddress.Parse(mask));

        // Assert
        Assert.Empty(hosts);
    }

    [Fact]
    public void Enumerate_ForIPv6_ReturnsNothing()
    {
        // Act
        var hosts = SubnetHosts.Enumerate(IPAddress.IPv6Loopback, IPAddress.Parse("255.255.255.0"));

        // Assert
        Assert.Empty(hosts);
    }
}
