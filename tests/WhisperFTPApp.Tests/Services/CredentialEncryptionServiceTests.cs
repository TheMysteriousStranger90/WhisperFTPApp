using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class CredentialEncryptionServiceTests
{
    private readonly CredentialEncryptionService _encryption = new();

    [Theory]
    [InlineData("s3cr3t")]
    [InlineData("пароль с пробелами 🔑")]
    public void Decrypt_OfEncryptedText_ReturnsOriginalText(string plainText)
    {
        // Arrange
        var encrypted = _encryption.Encrypt(plainText);

        // Act
        var decrypted = _encryption.Decrypt(encrypted);

        // Assert
        Assert.Equal(plainText, decrypted);
    }

    [Fact]
    public void Encrypt_ReturnsBase64CipherTextThatDiffersFromInput()
    {
        // Act
        var encrypted = _encryption.Encrypt("s3cr3t");

        // Assert
        Assert.NotEqual("s3cr3t", encrypted);
        Assert.NotEmpty(Convert.FromBase64String(encrypted));
    }

    [Fact]
    public void Encrypt_SameTextTwice_ProducesDifferentCipherTexts()
    {
        // Act
        var first = _encryption.Encrypt("s3cr3t");
        var second = _encryption.Encrypt("s3cr3t");

        // Assert: DPAPI salts every blob, so equal passwords are not recognisable in the database
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EncryptAndDecrypt_WithEmptyInput_ReturnEmptyString(string? input)
    {
        // Act
        var encrypted = _encryption.Encrypt(input!);
        var decrypted = _encryption.Decrypt(input!);

        // Assert
        Assert.Empty(encrypted);
        Assert.Empty(decrypted);
    }
}
