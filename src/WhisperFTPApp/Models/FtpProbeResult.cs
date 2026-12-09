namespace WhisperFTPApp.Models;

/// <summary>What a probe learned about an FTP server.</summary>
/// <param name="Banner">The 220 greeting text.</param>
/// <param name="SupportsTls">The server accepted AUTH TLS (explicit FTPS).</param>
/// <param name="AnonymousAllowed">Anonymous login worked; null when it was not tried.</param>
internal sealed record FtpProbeResult(string Banner, bool SupportsTls, bool? AnonymousAllowed);
