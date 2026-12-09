using System.Globalization;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Helpers;

namespace WhisperFTPApp.Validation;

/// <summary>The one place that checks what the user typed before a connection is attempted.</summary>
internal static class FtpConnectionValidator
{
    /// <summary>RFC 1635 anonymous FTP: the user name "anonymous" needs no password.</summary>
    public static bool IsAnonymous(string? username) =>
        string.Equals(username?.Trim(), AppConstants.AnonymousFtpUser, StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks the fields as typed; the port arrives as text from its box.</summary>
    public static ValidationResult Validate(string? address, string? username, string? password, string? port) =>
        Validate(address, username, password,
            int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0);

    public static ValidationResult Validate(string? address, string? username, string? password, int port)
    {
        if (string.IsNullOrWhiteSpace(address))
            return ValidationResult.Error("FTP address is required");

        if (string.IsNullOrWhiteSpace(username))
            return ValidationResult.Error("Username is required");

        if (string.IsNullOrWhiteSpace(password) && !IsAnonymous(username))
            return ValidationResult.Error("Password is required");

        if (port < 1 || port > 65535)
            return ValidationResult.Error("Port must be between 1 and 65535");

        if (!FtpAddress.TryParse(address, out _, out var unsupportedScheme))
            return ValidationResult.Error(unsupportedScheme
                ? "Address must use FTP protocol"
                : "Invalid FTP address format");

        return ValidationResult.Success();
    }

    public static ValidationResult ValidateRemotePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return ValidationResult.Error("Remote path is required");

        if (path.Contains("..", StringComparison.Ordinal))
            return ValidationResult.Error("Path traversal not allowed");

        return ValidationResult.Success();
    }
}
