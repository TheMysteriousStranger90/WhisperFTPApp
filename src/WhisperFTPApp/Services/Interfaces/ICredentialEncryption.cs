namespace WhisperFTPApp.Services.Interfaces;

public interface ICredentialEncryption
{
    /// <summary>Encrypts <paramref name="plainText"/> for storage. Throws when encryption fails; never returns plain text.</summary>
    string Encrypt(string plainText);

    /// <summary>
    /// Decrypts a value produced by <see cref="Encrypt"/>. Returns <see langword="false"/> when the value cannot be
    /// decrypted, for example when it was encrypted by another Windows user or on another computer.
    /// </summary>
    bool TryDecrypt(string cipherText, out string plainText);
}
