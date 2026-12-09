using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Services;

/// <summary>Encrypts saved FTP passwords with Windows DPAPI for the current user.</summary>
[SupportedOSPlatform("windows")]
internal sealed class CredentialEncryptionService : ICredentialEncryption
{
    private static readonly byte[] Entropy = "WhisperFTP_Salt_2024"u8.ToArray();

    // No try/catch: if DPAPI fails, the caller must not persist anything, least of all the plain text.
    public string Encrypt(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var encryptedBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encryptedBytes);
    }

    public bool TryDecrypt(string cipherText, out string plainText)
    {
        plainText = string.Empty;

        if (string.IsNullOrEmpty(cipherText))
            return true;

        var buffer = new byte[cipherText.Length];
        if (!Convert.TryFromBase64String(cipherText, buffer, out var length))
            return false;

        try
        {
            var plainBytes = ProtectedData.Unprotect(buffer.AsSpan(0, length).ToArray(), Entropy,
                DataProtectionScope.CurrentUser);
            plainText = Encoding.UTF8.GetString(plainBytes);
            return true;
        }
        catch (CryptographicException)
        {
            // Not a DPAPI blob of this user on this computer.
            return false;
        }
    }
}
