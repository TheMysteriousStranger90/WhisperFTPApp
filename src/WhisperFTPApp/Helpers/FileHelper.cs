using System.Globalization;

namespace WhisperFTPApp.Helpers;

internal static class FileHelper
{
    private static readonly string[] SizeSuffixes = { "B", "KB", "MB", "GB", "TB", "PB", "EB" };

    public static string FormatFileSize(long bytes)
    {
        if (bytes < 0) return "0 B";

        int i = 0;
        double dblBytes = bytes;

        while (dblBytes >= 1024 && i < SizeSuffixes.Length - 1)
        {
            dblBytes /= 1024;
            i++;
        }

        return string.Format(CultureInfo.InvariantCulture, "{0:0.##} {1}", dblBytes, SizeSuffixes[i]);
    }

}
