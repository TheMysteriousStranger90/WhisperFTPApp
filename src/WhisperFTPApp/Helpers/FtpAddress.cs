using System.Diagnostics.CodeAnalysis;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Enums;

namespace WhisperFTPApp.Helpers;

/// <summary>
/// A server address as the user types it: <c>host</c>, <c>host:port</c>, <c>ftp://host</c>,
/// <c>ftpes://host</c> (explicit TLS) or <c>ftps://host</c> (implicit TLS). A path after the host is ignored.
/// </summary>
internal sealed record FtpAddress(string Host, int? Port, FtpTlsMode TlsMode)
{
    // Parsed under a scheme Uri does not know, so it has no default port and a typed ":21" is kept.
    private const string ParseScheme = "ftp-address";

    /// <summary>The port to connect to: the one in the address, else the port option.</summary>
    /// <remarks>
    /// <c>ftps://</c> with the port option left at 21 means the implicit-TLS port 990: nobody runs implicit TLS
    /// on 21, and the option keeps its default when only the address was typed.
    /// </remarks>
    public int ResolvePort(int portOption) =>
        Port ?? (TlsMode == FtpTlsMode.Implicit && portOption == AppConstants.DefaultFtpPort
            ? AppConstants.DefaultImplicitFtpsPort
            : portOption);

    public static bool TryParse(string? input, [NotNullWhen(true)] out FtpAddress? address) =>
        TryParse(input, out address, out _);

    /// <param name="unsupportedScheme">True when the address names another protocol, such as <c>http://</c>.</param>
    public static bool TryParse(string? input, [NotNullWhen(true)] out FtpAddress? address,
        out bool unsupportedScheme)
    {
        address = null;
        unsupportedScheme = false;

        var text = input?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var tlsMode = FtpTlsMode.FromSettings;
        var separator = text.IndexOf("://", StringComparison.Ordinal);
        if (separator >= 0)
        {
            var scheme = text[..separator].ToUpperInvariant();
            switch (scheme)
            {
                case "FTP":
                    break;
                case "FTPES":
                    tlsMode = FtpTlsMode.Explicit;
                    break;
                case "FTPS":
                    tlsMode = FtpTlsMode.Implicit;
                    break;
                default:
                    unsupportedScheme = true;
                    return false;
            }

            text = text[(separator + 3)..];
        }

        if (!Uri.TryCreate($"{ParseScheme}://{text}", UriKind.Absolute, out var uri)
            || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        // IdnHost drops the brackets of an IPv6 address and turns a Unicode name into punycode.
        address = new FtpAddress(uri.IdnHost, uri.Port > 0 ? uri.Port : null, tlsMode);
        return true;
    }
}
