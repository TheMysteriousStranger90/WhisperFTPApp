using WhisperFTPApp.Models;

namespace WhisperFTPApp.Helpers;

/// <summary>
/// Reads a local folder for the file list. This is disk (often network or removable) I/O that can take
/// seconds: call it off the UI thread.
/// </summary>
internal static class LocalDirectoryReader
{
    // Show hidden and system entries like before; skip entries the user may not open instead of failing.
    private static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0
    };

    /// <summary>".." first (when there is a parent folder), then folders, then files.</summary>
    /// <exception cref="UnauthorizedAccessException">The folder itself cannot be opened.</exception>
    /// <exception cref="IOException">The folder or drive is not available (e.g. a drive that is not ready).</exception>
    public static List<FileSystemItem> Read(string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);

        var directory = new DirectoryInfo(path);
        var items = new List<FileSystemItem>();

        if (directory.Parent is { } parent)
        {
            items.Add(new FileSystemItem
            {
                Name = "..",
                FullPath = parent.FullName,
                IsDirectory = true,
                Modified = parent.LastWriteTime,
                Type = "Directory"
            });
        }

        foreach (var subdirectory in directory.EnumerateDirectories("*", Options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            items.Add(new FileSystemItem
            {
                Name = subdirectory.Name,
                FullPath = subdirectory.FullName,
                IsDirectory = true,
                Modified = subdirectory.LastWriteTime,
                Type = "Directory"
            });
        }

        foreach (var file in directory.EnumerateFiles("*", Options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            items.Add(new FileSystemItem
            {
                Name = file.Name,
                FullPath = file.FullName,
                IsDirectory = false,
                Size = file.Length,
                Modified = file.LastWriteTime,
                Type = file.Extension
            });
        }

        return items;
    }
}
