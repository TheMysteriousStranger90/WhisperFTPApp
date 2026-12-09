namespace WhisperFTPApp.Enums;

public enum WifiUnavailableReason
{
    /// <summary>No wireless adapter, the WLAN AutoConfig service is stopped, or wlanapi.dll is missing.</summary>
    NoWifi,

    /// <summary>
    /// Windows refused (ERROR_ACCESS_DENIED): since Windows 11 24H2 apps may read Wi-Fi networks only with
    /// location access, because access point addresses reveal where the computer is.
    /// </summary>
    LocationAccessDenied,
}
