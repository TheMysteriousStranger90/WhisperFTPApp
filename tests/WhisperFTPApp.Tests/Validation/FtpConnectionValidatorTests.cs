using WhisperFTPApp.Validation;

namespace WhisperFTPApp.Tests.Validation;

public sealed class FtpConnectionValidatorTests
{
    [Theory]
    [InlineData("ftp.example.com")]
    [InlineData("ftp://ftp.example.com")]
    [InlineData("FTP://ftp.example.com")]
    [InlineData("192.168.1.10")]
    [InlineData("ftps://ftp.example.com")]
    [InlineData("ftpes://ftp.example.com:2121")]
    public void Validate_WithValidInput_ReturnsSuccess(string address)
    {
        // Act
        var result = FtpConnectionValidator.Validate(address, "user", "secret", 21);

        // Assert
        Assert.True(result.IsValid);
        Assert.Empty(result.ErrorMessage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithMissingAddress_ReturnsError(string? address)
    {
        // Act
        var result = FtpConnectionValidator.Validate(address, "user", "secret", 21);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("FTP address is required", result.ErrorMessage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithMissingUsername_ReturnsError(string? username)
    {
        // Act
        var result = FtpConnectionValidator.Validate("ftp.example.com", username, "secret", 21);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Username is required", result.ErrorMessage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Validate_WithPortOutOfRange_ReturnsError(int port)
    {
        // Act
        var result = FtpConnectionValidator.Validate("ftp.example.com", "user", "secret", port);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Port must be between 1 and 65535", result.ErrorMessage);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(990)]
    [InlineData(65535)]
    public void Validate_WithPortAtBoundary_ReturnsSuccess(int port)
    {
        // Act
        var result = FtpConnectionValidator.Validate("ftp.example.com", "user", "secret", port);

        // Assert
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_WithMalformedAddress_ReturnsFormatError()
    {
        // Act
        var result = FtpConnectionValidator.Validate("ftp://exa mple.com:abc", "user", "secret", 21);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Invalid FTP address format", result.ErrorMessage);
    }

    [Theory]
    [InlineData("anonymous")]
    [InlineData("Anonymous")]
    public void Validate_AnonymousWithoutPassword_ReturnsSuccess(string username)
    {
        // Act
        var result = FtpConnectionValidator.Validate("ftp.example.com", username, "", 21);

        // Assert: RFC 1635 anonymous FTP needs no password; it used to be rejected
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_NamedUserWithoutPassword_ReturnsError()
    {
        // Act
        var result = FtpConnectionValidator.Validate("ftp.example.com", "user", "", 21);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Password is required", result.ErrorMessage);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("-21")]
    [InlineData("70000")]
    public void Validate_WithPortTextThatIsNotAPort_ReturnsPortError(string port)
    {
        // Act
        var result = FtpConnectionValidator.Validate("ftp.example.com", "user", "secret", port);

        // Assert: the view model used to throw its own "Invalid port number" before validating
        Assert.False(result.IsValid);
        Assert.Equal("Port must be between 1 and 65535", result.ErrorMessage);
    }

    [Fact]
    public void Validate_WithAnotherProtocol_ReturnsProtocolError()
    {
        // Act
        var result = FtpConnectionValidator.Validate("http://example.com", "user", "secret", 21);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Address must use FTP protocol", result.ErrorMessage);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/pub/files")]
    public void ValidateRemotePath_WithRegularPath_ReturnsSuccess(string path)
    {
        // Act
        var result = FtpConnectionValidator.ValidateRemotePath(path);

        // Assert
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ValidateRemotePath_WithMissingPath_ReturnsError(string? path)
    {
        // Act
        var result = FtpConnectionValidator.ValidateRemotePath(path);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Remote path is required", result.ErrorMessage);
    }

    [Fact]
    public void ValidateRemotePath_WithParentTraversal_ReturnsError()
    {
        // Act
        var result = FtpConnectionValidator.ValidateRemotePath("/pub/../etc");

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Path traversal not allowed", result.ErrorMessage);
    }
}
