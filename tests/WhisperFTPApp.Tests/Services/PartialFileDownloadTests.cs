using FluentFTP;
using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

public sealed class PartialFileDownloadTests : IDisposable
{
    private const string ExistingContent = "the user's existing file";
    private const string DownloadedContent = "freshly downloaded content";

    private readonly TempDirectory _directory = new();
    private readonly string _localPath;

    public PartialFileDownloadTests()
    {
        _localPath = Path.Combine(_directory.Path, "report.pdf");
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task RunAsync_WhenDownloadSucceeds_ReplacesExistingFileAndRemovesPartialFile()
    {
        // Arrange
        await File.WriteAllTextAsync(_localPath, ExistingContent, CancellationToken);

        // Act
        var status = await PartialFileDownload.RunAsync(_localPath, WriteAndReturnAsync(FtpStatus.Success));

        // Assert
        Assert.Equal(FtpStatus.Success, status);
        Assert.Equal(DownloadedContent, await File.ReadAllTextAsync(_localPath, CancellationToken));
        Assert.False(File.Exists(PartialFileDownload.GetPartialPath(_localPath)));
    }

    [Fact]
    public async Task RunAsync_WhenTargetDoesNotExist_CreatesIt()
    {
        // Act
        await PartialFileDownload.RunAsync(_localPath, WriteAndReturnAsync(FtpStatus.Success));

        // Assert
        Assert.Equal(DownloadedContent, await File.ReadAllTextAsync(_localPath, CancellationToken));
    }

    [Fact]
    public async Task RunAsync_WhenDownloadFailsMidway_KeepsExistingFileAndRemovesPartialFile()
    {
        // Arrange
        await File.WriteAllTextAsync(_localPath, ExistingContent, CancellationToken);

        // Act
        var exception = await Record.ExceptionAsync(() => PartialFileDownload.RunAsync(_localPath, async partialPath =>
        {
            await File.WriteAllTextAsync(partialPath, "half of the dow", CancellationToken);
            throw new IOException("Connection reset by peer");
        }));

        // Assert: the old code deleted the user's file here
        Assert.IsType<IOException>(exception);
        Assert.Equal(ExistingContent, await File.ReadAllTextAsync(_localPath, CancellationToken));
        Assert.False(File.Exists(PartialFileDownload.GetPartialPath(_localPath)));
    }

    [Fact]
    public async Task RunAsync_WhenDownloadIsCancelled_KeepsExistingFileAndRethrows()
    {
        // Arrange
        await File.WriteAllTextAsync(_localPath, ExistingContent, CancellationToken);

        // Act
        var exception = await Record.ExceptionAsync(() => PartialFileDownload.RunAsync(_localPath, async partialPath =>
        {
            await File.WriteAllTextAsync(partialPath, "half", CancellationToken);
            throw new OperationCanceledException();
        }));

        // Assert
        Assert.IsType<OperationCanceledException>(exception);
        Assert.Equal(ExistingContent, await File.ReadAllTextAsync(_localPath, CancellationToken));
        Assert.False(File.Exists(PartialFileDownload.GetPartialPath(_localPath)));
    }

    [Fact]
    public async Task RunAsync_WhenDownloadReportsFailure_KeepsExistingFileAndRemovesPartialFile()
    {
        // Arrange
        await File.WriteAllTextAsync(_localPath, ExistingContent, CancellationToken);

        // Act
        var status = await PartialFileDownload.RunAsync(_localPath, WriteAndReturnAsync(FtpStatus.Failed));

        // Assert
        Assert.Equal(FtpStatus.Failed, status);
        Assert.Equal(ExistingContent, await File.ReadAllTextAsync(_localPath, CancellationToken));
        Assert.False(File.Exists(PartialFileDownload.GetPartialPath(_localPath)));
    }

    [Fact]
    public async Task RunAsync_WhenTargetIsLocked_KeepsExistingFileAndRemovesPartialFile()
    {
        // Arrange: e.g. the file is open in another program without sharing
        await File.WriteAllTextAsync(_localPath, ExistingContent, CancellationToken);
        var exception = default(Exception);

        // Act
        await using (new FileStream(_localPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            exception = await Record.ExceptionAsync(
                () => PartialFileDownload.RunAsync(_localPath, WriteAndReturnAsync(FtpStatus.Success)));
        }

        // Assert: Windows reports replacing a locked file as UnauthorizedAccessException (access denied)
        Assert.IsType<UnauthorizedAccessException>(exception);
        Assert.Equal(ExistingContent, await File.ReadAllTextAsync(_localPath, CancellationToken));
        Assert.False(File.Exists(PartialFileDownload.GetPartialPath(_localPath)));
    }

    private static Func<string, Task<FtpStatus>> WriteAndReturnAsync(FtpStatus status) =>
        async partialPath =>
        {
            await File.WriteAllTextAsync(partialPath, DownloadedContent, CancellationToken);
            return status;
        };
}
