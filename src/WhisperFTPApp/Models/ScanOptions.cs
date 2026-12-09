namespace WhisperFTPApp.Models;

/// <summary>How a Wi-Fi + FTP scan behaves.</summary>
/// <param name="TryAnonymousLogin">
/// Log in as "anonymous" to every FTP server found, to tell whether it allows that. Off by default: it is a login
/// attempt on someone else's server.
/// </param>
public sealed record ScanOptions(bool TryAnonymousLogin);
