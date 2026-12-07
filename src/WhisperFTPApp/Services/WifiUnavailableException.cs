namespace WhisperFTPApp.Services;

/// <summary>
/// Thrown when the Windows WLAN API cannot be used: no wireless adapter, the WLAN AutoConfig
/// service is stopped, or wlanapi.dll is missing (for example on Windows Server without the feature).
/// </summary>
public sealed class WifiUnavailableException : Exception
{
    public WifiUnavailableException()
        : base("Wi-Fi is not available on this computer.")
    {
    }

    public WifiUnavailableException(string message)
        : base(message)
    {
    }

    public WifiUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
