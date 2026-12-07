using System.Runtime.InteropServices;

namespace WhisperFTPApp.Utils;

/// <summary>Detects whether the app runs from its MSIX package (Microsoft Store build).</summary>
internal static partial class PackageIdentity
{
    private const int ErrorSuccess = 0;

    // PACKAGE_FAMILY_NAME_MAX_LENGTH is 64; leave room for the terminating null.
    private const int FamilyNameBufferLength = 128;

    /// <summary>The package family name, or <see langword="false"/> when the app is not packaged.</summary>
    public static bool TryGetFamilyName(out string familyName)
    {
        familyName = string.Empty;

        var length = (uint)FamilyNameBufferLength;
        var buffer = new char[FamilyNameBufferLength];

        // Returns APPMODEL_ERROR_NO_PACKAGE (15700) for an unpackaged process.
        if (GetCurrentPackageFamilyName(ref length, buffer) != ErrorSuccess || length == 0)
        {
            return false;
        }

        familyName = new string(buffer, 0, (int)length - 1);
        return true;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetCurrentPackageFamilyName(ref uint packageFamilyNameLength,
        [Out] char[] packageFamilyName);
}
