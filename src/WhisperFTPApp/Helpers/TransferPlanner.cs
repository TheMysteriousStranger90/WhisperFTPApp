using WhisperFTPApp.Configurations;
using WhisperFTPApp.Models;
using WhisperFTPApp.Models.Transfer;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Helpers;

/// <summary>
/// Turns the user's selection into a flat list of folders to create and files to transfer, so every file
/// gets its own result and the overall progress can be measured in bytes.
/// </summary>
internal static class TransferPlanner
{
    private static readonly EnumerationOptions LocalEnumeration = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0
    };

    /// <summary>Plans an upload. Walks local folders: disk I/O, call it off the UI thread.</summary>
    public static TransferPlan PlanUpload(IEnumerable<FileSystemItem> items, string remoteDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(remoteDirectory);

        var directories = new List<string>();
        var files = new List<TransferEntry>();
        var failures = new List<TransferFailure>();

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (item.IsDirectory)
            {
                AddLocalDirectory(new DirectoryInfo(item.FullPath), remoteDirectory, string.Empty,
                    directories, files, failures, cancellationToken);
            }
            else
            {
                files.Add(new TransferEntry(item.FullPath, RemotePath.Combine(remoteDirectory, item.Name),
                    new FileInfo(item.FullPath).Length, item.Name, IsSelectedItem: true));
            }
        }

        return new TransferPlan(directories, files, failures);
    }

    /// <summary>Plans a download. Lists remote folders through <paramref name="ftpService"/>.</summary>
    public static async Task<TransferPlan> PlanDownloadAsync(IFtpService ftpService, FtpConfiguration configuration,
        IEnumerable<FileSystemItem> items, string localDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ftpService);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(localDirectory);

        var directories = new List<string>();
        var files = new List<TransferEntry>();
        var failures = new List<TransferFailure>();

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (item.IsDirectory)
            {
                await AddRemoteDirectoryAsync(ftpService, configuration, item, localDirectory, string.Empty,
                    directories, files, failures, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                files.Add(new TransferEntry(item.FullPath, Path.Combine(localDirectory, item.Name), item.Size,
                    item.Name, IsSelectedItem: true));
            }
        }

        return new TransferPlan(directories, files, failures);
    }

    private static void AddLocalDirectory(DirectoryInfo directory, string remoteParent, string displayParent,
        List<string> directories, List<TransferEntry> files, List<TransferFailure> failures,
        CancellationToken cancellationToken)
    {
        var remoteDirectory = RemotePath.Combine(remoteParent, directory.Name);
        var displayName = DisplayPath(displayParent, directory.Name);
        directories.Add(remoteDirectory);

        try
        {
            foreach (var file in directory.EnumerateFiles("*", LocalEnumeration))
            {
                cancellationToken.ThrowIfCancellationRequested();
                files.Add(new TransferEntry(file.FullName, RemotePath.Combine(remoteDirectory, file.Name), file.Length,
                    DisplayPath(displayName, file.Name), IsSelectedItem: false));
            }

            foreach (var subdirectory in directory.EnumerateDirectories("*", LocalEnumeration))
            {
                AddLocalDirectory(subdirectory, remoteDirectory, displayName, directories, files, failures,
                    cancellationToken);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failures.Add(new TransferFailure(displayName, ex.Message));
        }
    }

    private static async Task AddRemoteDirectoryAsync(IFtpService ftpService, FtpConfiguration configuration,
        FileSystemItem directory, string localParent, string displayParent, List<string> directories,
        List<TransferEntry> files, List<TransferFailure> failures, CancellationToken cancellationToken)
    {
        var localDirectory = Path.Combine(localParent, directory.Name);
        var displayName = DisplayPath(displayParent, directory.Name);
        directories.Add(localDirectory);

        IEnumerable<FileSystemItem> children;
        try
        {
            children = await ftpService.ListDirectoryAsync(configuration, directory.FullPath, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            failures.Add(new TransferFailure(displayName, ex.Message));
            return;
        }

        foreach (var child in children.Where(c => c.Name is not ("." or "..")))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (child.IsDirectory)
            {
                await AddRemoteDirectoryAsync(ftpService, configuration, child, localDirectory, displayName,
                    directories, files, failures, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                files.Add(new TransferEntry(child.FullPath, Path.Combine(localDirectory, child.Name), child.Size,
                    DisplayPath(displayName, child.Name), IsSelectedItem: false));
            }
        }
    }

    private static string DisplayPath(string parent, string name) =>
        string.IsNullOrEmpty(parent) ? name : $"{parent}/{name}";
}
