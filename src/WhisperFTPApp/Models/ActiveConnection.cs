using WhisperFTPApp.Configurations;

namespace WhisperFTPApp.Models;

/// <summary>An open session: the address as the user typed it (saved in history) and the settings it used.</summary>
internal sealed record ActiveConnection(string TypedAddress, FtpConfiguration Configuration);
