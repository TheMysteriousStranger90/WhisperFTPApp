namespace WhisperFTPApp.Enums;

/// <summary>How the scheme of a typed address asks for TLS.</summary>
internal enum FtpTlsMode
{
    /// <summary><c>host</c> or <c>ftp://host</c>: the "SSL" option decides.</summary>
    FromSettings,

    /// <summary><c>ftpes://host</c>: explicit TLS (AUTH TLS on the control port).</summary>
    Explicit,

    /// <summary><c>ftps://host</c>: implicit TLS, the connection is encrypted from the start (port 990).</summary>
    Implicit,
}
