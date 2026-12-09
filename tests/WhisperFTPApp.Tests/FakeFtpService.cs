using System.Collections.Concurrent;
using FluentFTP.Exceptions;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Tests;

/// <summary>
/// Stands in for the FTP server boundary in view model tests: listings answer when the test says so,
/// transfers are recorded, and single files or folders can be made to fail.
/// </summary>
internal sealed class FakeFtpService : IFtpService
{
    private readonly ConcurrentDictionary<string, TaskCompletionSource<IEnumerable<FileSystemItem>>> _listings = new();

    public ConcurrentQueue<string> Uploaded { get; } = new();
    public ConcurrentQueue<string> Downloaded { get; } = new();
    public ConcurrentQueue<string> CreatedDirectories { get; } = new();
    public ConcurrentQueue<string> Deleted { get; } = new();

    /// <summary>Remote folders that already exist: creating them fails with 550, as on a real server.</summary>
    public HashSet<string> ExistingRemoteDirectories { get; } = [];

    /// <summary>Remote files that already exist.</summary>
    public HashSet<string> ExistingRemoteFiles { get; } = [];

    /// <summary>Remote paths whose upload or download fails with "550 Permission denied".</summary>
    public HashSet<string> FailingTransfers { get; } = [];

    /// <summary>Runs before every upload or download with its remote path, e.g. to cancel mid-transfer.</summary>
    public Action<string>? BeforeTransfer { get; set; }

    /// <summary>Makes the listing of <paramref name="path"/> answer with files of the given names.</summary>
    public void CompleteListing(string path, params string[] fileNames) =>
        SetListing(path, [.. fileNames.Select(name => File(path, name, 0))]);

    /// <summary>Makes the listing of <paramref name="path"/> answer with the given items.</summary>
    public void SetListing(string path, params FileSystemItem[] items) => GetListing(path).TrySetResult(items);

    /// <summary>Makes the listing of <paramref name="path"/> fail.</summary>
    public void FailListing(string path) =>
        GetListing(path).TrySetException(new FtpCommandException("550", "Permission denied"));

    public static FileSystemItem File(string directory, string name, long size) => new()
    {
        Name = name,
        FullPath = $"{directory.TrimEnd('/')}/{name}",
        Size = size,
    };

    public static FileSystemItem Folder(string directory, string name) => new()
    {
        Name = name,
        FullPath = $"{directory.TrimEnd('/')}/{name}",
        IsDirectory = true,
    };

    public Task<IEnumerable<FileSystemItem>> ListDirectoryAsync(FtpConfiguration configuration, string path = "/",
        CancellationToken cancellationToken = default) =>
        GetListing(path).Task.WaitAsync(cancellationToken);

    public Task CreateDirectoryAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default)
    {
        if (ExistingRemoteDirectories.Contains(remotePath))
        {
            throw new FtpCommandException("550", "Directory already exists");
        }

        CreatedDirectories.Enqueue(remotePath);
        return Task.CompletedTask;
    }

    public Task<bool> FileExistsAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(ExistingRemoteFiles.Contains(remotePath));

    public Task UploadFileAsync(FtpConfiguration configuration, string localPath, string remotePath,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        Transfer(remotePath, progress, cancellationToken);
        Uploaded.Enqueue(remotePath);
        return Task.CompletedTask;
    }

    public async Task DownloadFileAsync(FtpConfiguration configuration, string remotePath, string localPath,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        Transfer(remotePath, progress, cancellationToken);
        await System.IO.File.WriteAllTextAsync(localPath, remotePath, cancellationToken);
        Downloaded.Enqueue(remotePath);
    }

    private void Transfer(string remotePath, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        BeforeTransfer?.Invoke(remotePath);
        cancellationToken.ThrowIfCancellationRequested();

        if (FailingTransfers.Contains(remotePath))
        {
            throw new FtpCommandException("550", "Permission denied");
        }

        progress?.Report(50);
        progress?.Report(100);
    }

    private TaskCompletionSource<IEnumerable<FileSystemItem>> GetListing(string path) =>
        _listings.GetOrAdd(path, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

    /// <summary>Every connect succeeds: the fake has no session to open.</summary>
    public Task<bool> ConnectAsync(FtpConfiguration configuration, CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<bool> TestSecureConnectionAsync(FtpConfiguration configuration,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task DeleteDirectoryAsync(FtpConfiguration configuration, string path,
        CancellationToken cancellationToken = default)
    {
        Deleted.Enqueue(path);
        return Task.CompletedTask;
    }

    public Task<bool> DirectoryExistsAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<string> GetWorkingDirectoryAsync(FtpConfiguration configuration,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task UploadFileWithResumeAsync(FtpConfiguration configuration, string localPath, string remotePath,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DeleteFileAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default)
    {
        Deleted.Enqueue(remotePath);
        return Task.CompletedTask;
    }

    public Task RenameAsync(FtpConfiguration configuration, string currentName, string newName,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<long?> GetFileSizeAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<DateTime?> GetFileModifiedTimeAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<FileSystemItem> GetFileDetailsAsync(FtpConfiguration configuration, string remotePath,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
