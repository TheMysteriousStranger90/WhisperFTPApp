using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using NativeWifi;

namespace WhisperFTPApp.Utils;

internal static class NetworkUtils
{
    public static string GetStringForSSID(Wlan.Dot11Ssid ssid)
    {
        return Encoding.ASCII.GetString(ssid.SSID, 0, (int)ssid.SSIDLength);
    }

    public static string GetMacAddress(byte[] macAddr)
    {
        ArgumentNullException.ThrowIfNull(macAddr);
        var str = new string[macAddr.Length];
        for (int i = 0; i < macAddr.Length; i++)
        {
            str[i] = macAddr[i].ToString("x2", CultureInfo.InvariantCulture);
        }

        return string.Join(":", str);
    }

    /// <summary>
    /// The security of each visible network by SSID, from one GetAvailableNetworkList call per interface and scan
    /// (it used to be called again for every access point found).
    /// </summary>
    public static Dictionary<string, string> GetSecurityTypes(WlanClient.WlanInterface wlanIface)
    {
        ArgumentNullException.ThrowIfNull(wlanIface);

        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var network in wlanIface.GetAvailableNetworkList(0))
        {
            types.TryAdd(GetStringForSSID(network.dot11Ssid), GetSecurityType(network));
        }

        return types;
    }

    public static string GetSecurityType(Wlan.WlanAvailableNetwork network)
    {
        if (network.dot11Ssid.SSIDLength == 0)
        {
            return "Unknown";
        }

        if (!network.securityEnabled)
        {
            return "IEEE80211_Open";
        }

        return network.dot11DefaultAuthAlgorithm switch
        {
            Wlan.Dot11AuthAlgorithm.RSNA => "WPA2",
            Wlan.Dot11AuthAlgorithm.WPA => "WPA",
            Wlan.Dot11AuthAlgorithm.WPA_PSK => "WPA_PSK",
            Wlan.Dot11AuthAlgorithm.IEEE80211_Open => "Open",
            _ => network.dot11DefaultAuthAlgorithm.ToString()
        };
    }

    public static int GetChannelFromFrequency(uint frequency)
    {
        uint[] channelFrequencies24GHz =
        {
            2412000, 2417000, 2422000, 2427000, 2432000, 2437000, 2442000, 2447000, 2452000, 2457000, 2462000, 2467000,
            2472000, 2484000
        };

        for (int channel = 1; channel <= 14; channel++)
        {
            if (frequency == channelFrequencies24GHz[channel - 1])
            {
                return channel;
            }
        }

        return (int)((frequency - 5000000) / 5000);
    }

    /// <summary>The IPv4 address and mask of an adapter, or null when it has none.</summary>
    public static UnicastIPAddressInformation? GetIPv4Unicast(NetworkInterface adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        return adapter.GetIPProperties().UnicastAddresses
            .FirstOrDefault(address => address.Address.AddressFamily == AddressFamily.InterNetwork);
    }

    /// <summary>
    /// The network adapter of a Wi-Fi interface, matched by its GUID. The first wireless adapter that is up is
    /// not necessarily the one the WLAN API reports as connected (a PC can have two Wi-Fi adapters).
    /// </summary>
    public static NetworkInterface? FindAdapter(Guid interfaceGuid) =>
        NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(adapter => Guid.TryParse(adapter.Id, out var id) && id == interfaceGuid);
}
