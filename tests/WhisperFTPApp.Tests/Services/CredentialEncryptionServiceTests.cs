using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class CredentialEncryptionServiceTests
{
    private readonly CredentialEncryptionService _encryption = new();

    [Theory]
    [InlineData("s3cr3t")]
    [InlineData("пароль с пробелами 🔑")]
    public void TryDecrypt_OfEncryptedText_ReturnsOriginalText(string plainText)
    {
        // Arrange
        var encrypted = _encryption.Encrypt(plainText);

        // Act
        var decrypted = _encryption.TryDecrypt(encrypted, out var result);

        // Assert
        Assert.True(decrypted);
        Assert.Equal(plainText, result);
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
    public void Encrypt_WithEmptyInput_ReturnsEmptyString(string? input)
    {
        // Act
        var encrypted = _encryption.Encrypt(input!);

        // Assert
        Assert.Empty(encrypted);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void TryDecrypt_WithEmptyInput_SucceedsWithEmptyText(string? input)
    {
        // Act
        var decrypted = _encryption.TryDecrypt(input!, out var result);

        // Assert
        Assert.True(decrypted);
        Assert.Empty(result);
    }

    [Theory]
    [InlineData("not base64 at all!")]
    [InlineData("c2VjcmV0")] // valid base64 ("secret"), but not a DPAPI blob
    public void TryDecrypt_WithValueThatIsNotADpapiBlob_FailsWithoutReturningTheInput(string storedValue)
    {
        // Act
        var decrypted = _encryption.TryDecrypt(storedValue, out var result);

        // Assert: the old Decrypt returned the stored value as the "password"
        Assert.False(decrypted);
        Assert.Empty(result);
    }
}
