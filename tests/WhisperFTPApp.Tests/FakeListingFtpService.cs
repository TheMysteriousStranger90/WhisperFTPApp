using System.Collections.Concurrent;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Tests;

/// <summary>
/// Stands in for the FTP server boundary when a test must decide exactly when each folder listing
/// answers. Only listing is supported; every other operation is outside what these tests exercise.
/// </summary>
internal sealed class FakeListingFtpService : IFtpService
{
    private readonly ConcurrentDictionary<string, TaskCompletionSource<IEnumerable<FileSystemItem>>> _listings = new();

    /// <summary>Makes the listing of <paramref name="path"/> answer with files of the given names.</summary>
    public void CompleteListing(string path, params string[] fileNames) =>
        GetListing(path).TrySetResult(
        [
            .. fileNames.Select(name => new FileSystemItem { Name = name, FullPath = $"{path.TrimEnd('/')}/{name}" })
        ]);

    public Task<IEnumerable<FileSystemItem>> ListDirectoryAsync(FtpConfiguration configuration, string path = "/",
        CancellationToken cancellationToken = default) =>
        GetListing(path).Task.WaitAsync(cancellationToken);

    private TaskCompletionSource<IEnumerable<FileSystemItem>> GetListing(string path) =>
        _listings.GetOrAdd(path, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

    public Task<bool> ConnectAsync(FtpConfiguration configuration, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DisconnectAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<bool> TestSecureConnectionAsync(FtpConfiguration configuration,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task CreateDirectoryAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task DeleteDirectoryAsync(FtpConfiguration configuration, string path,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<bool> DirectoryExistsAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<string> GetWorkingDirectoryAsync(FtpConfiguration configuration,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task UploadFileAsync(FtpConfiguration configuration, string localPath, string remotePath,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task UploadFileWithResumeAsync(FtpConfiguration configuration, string localPath, string remotePath,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DownloadFileAsync(FtpConfiguration configuration, string remotePath, string localPath,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DeleteFileAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task RenameAsync(FtpConfiguration configuration, string currentName, string newName,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<bool> FileExistsAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<long?> GetFileSizeAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<DateTime?> GetFileModifiedTimeAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<FileSystemItem> GetFileDetailsAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
