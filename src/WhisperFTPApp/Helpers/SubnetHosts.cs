using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace WhisperFTPApp.Helpers;

/// <summary>The other host addresses of an IPv4 subnet: what the FTP scan probes.</summary>
internal static class SubnetHosts
{
    /// <summary>A /22. Larger subnets (a /16 has 65,534 hosts) are narrowed to the /24 around this computer.</summary>
    public const int DefaultMaxHosts = 1022;

    private const uint Slash24 = 0xFFFFFF00;

    /// <summary>
    /// Every host address of the subnet of <paramref name="address"/>/<paramref name="mask"/> except the network,
    /// broadcast and <paramref name="address"/> itself, in ascending order. Empty for IPv6, /31 and /32.
    /// </summary>
    public static IReadOnlyList<IPAddress> Enumerate(IPAddress address, IPAddress mask, int maxHosts = DefaultMaxHosts)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(mask);

        if (address.AddressFamily != AddressFamily.InterNetwork || mask.AddressFamily != AddressFamily.InterNetwork)
        {
            return [];
        }

        var own = ToUInt32(address);
        var maskBits = ToUInt32(mask);

        // /32 and /31 leave no other host to probe.
        if (~maskBits < 2)
        {
            return [];
        }

        if (~maskBits - 1 > (uint)maxHosts)
        {
            maskBits = Slash24;
        }

        var network = own & maskBits;
        var broadcast = network | ~maskBits;

        var hosts = new List<IPAddress>((int)(broadcast - network - 1));
        for (var host = network + 1; host < broadcast; host++)
        {
            if (host != own)
            {
                hosts.Add(ToAddress(host));
            }
        }

        return hosts;
    }

    private static uint ToUInt32(IPAddress address) => BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());

    private static IPAddress ToAddress(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return new IPAddress(bytes);
    }
}
