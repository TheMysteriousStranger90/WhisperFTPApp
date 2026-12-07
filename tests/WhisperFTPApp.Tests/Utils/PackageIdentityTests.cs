using WhisperFTPApp.Utils;

namespace WhisperFTPApp.Tests.Utils;

public sealed class PackageIdentityTests
{
    [Fact]
    public void TryGetFamilyName_WhenRunningUnpackaged_ReturnsFalse()
    {
        // Act: the test host is a plain executable, not an MSIX package
        var packaged = PackageIdentity.TryGetFamilyName(out var familyName);

        // Assert
        Assert.False(packaged);
        Assert.Empty(familyName);
    }
}
