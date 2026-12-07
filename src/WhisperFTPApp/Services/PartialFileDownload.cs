using FluentFTP;
using WhisperFTPApp.Logger;

namespace WhisperFTPApp.Services;

/// <summary>
/// Downloads into a temporary "*.part" file next to the target and replaces the target only after a
/// successful download, so a failed or cancelled download never destroys a file that already existed.
/// </summary>
internal static class PartialFileDownload
{
    public const string Extension = ".part";

    public static string GetPartialPath(string localPath) => localPath + Extension;

    /// <param name="localPath">The final file. It is replaced only if <paramref name="downloadTo"/> succeeds.</param>
    /// <param name="downloadTo">Downloads to the path it is given and reports the FluentFTP status.</param>
    public static async Task<FtpStatus> RunAsync(string localPath, Func<string, Task<FtpStatus>> downloadTo)
    {
        ArgumentNullException.ThrowIfNull(localPath);
        ArgumentNullException.ThrowIfNull(downloadTo);

        var partialPath = GetPartialPath(localPath);

        try
        {
            var status = await downloadTo(partialPath).ConfigureAwait(false);

            if (status == FtpStatus.Success)
            {
                File.Move(partialPath, localPath, overwrite: true);
            }
            else
            {
                DeletePartialFile(partialPath);
            }

            return status;
        }
        catch
        {
            // Failure, cancellation or a locked target: drop only our temporary file, never the user's file.
            DeletePartialFile(partialPath);
            throw;
        }
    }

    private static void DeletePartialFile(string partialPath)
    {
        try
        {
            File.Delete(partialPath);
        }
        catch (IOException ex)
        {
            StaticFileLogger.LogWarning($"Could not delete partial download {partialPath}: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            StaticFileLogger.LogWarning($"Could not delete partial download {partialPath}: {ex.Message}");
        }
    }
}
