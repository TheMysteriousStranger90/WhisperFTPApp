using System.Diagnostics;
using System.Globalization;
using WhisperFTPApp.Assets;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Models;
using WhisperFTPApp.Models.Transfer;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class TransferViewModelTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly FakeFtpService _ftp = new();
    private readonly TransferViewModel _viewModel;
    private readonly List<string> _statusMessages = [];
    private readonly StatusService _status = new();
    private readonly IDisposable _statusSubscription;

    public TransferViewModelTests()
    {
        _viewModel = new TransferViewModel(_ftp, () => new FtpConfiguration
        {
            FtpAddress = "127.0.0.1",
            Username = "user",
            Password = "secret",
        }, _status, new LocalizationService());
        _statusSubscription = _status.Messages.Subscribe(_statusMessages.Add);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _statusSubscription.Dispose();
        _status.Dispose();
        _directory.Dispose();
    }

    [Fact]
    public async Task UploadAsync_WhenOneFileInAFolderFails_ReportsThatFileAndUploadsTheOthers()
    {
        // Arrange
        var folder = CreateLocalFolder("folder", "a.txt", "b.txt", "c.txt");
        _ftp.FailingTransfers.Add("/pub/folder/b.txt");

        // Act
        var result = await _viewModel.UploadAsync(new TransferRequest([folder], "/pub"), CancellationToken);

        // Assert: the old code logged the error and still counted the folder as a success
        Assert.Equal(2, result.SuccessCount);
        Assert.Equal(1, result.FailCount);
        Assert.Equal(["folder/b.txt"], result.FailedItems);
        Assert.Equal(["/pub/folder/a.txt", "/pub/folder/c.txt"], _ftp.Uploaded);
    }

    [Fact]
    public async Task UploadAsync_IntoAFolderThatAlreadyExistsOnTheServer_StillUploadsItsFiles()
    {
        // Arrange: creating it answers 550; the old code caught WebException and aborted the folder
        var folder = CreateLocalFolder("folder", "a.txt");
        _ftp.ExistingRemoteDirectories.Add("/pub/folder");

        // Act
        var result = await _viewModel.UploadAsync(new TransferRequest([folder], "/pub"), CancellationToken);

        // Assert
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(["/pub/folder/a.txt"], _ftp.Uploaded);
    }

    [Fact]
    public async Task UploadAsync_WhenCancelled_StopsAfterTheCurrentFileAndSaysSo()
    {
        // Arrange: the user presses Cancel while the second file is being sent
        var folder = CreateLocalFolder("folder", "a.txt", "b.txt", "c.txt");
        using var cancellation = new CancellationTokenSource();
        _ftp.BeforeTransfer = path =>
        {
            if (path.EndsWith("b.txt", StringComparison.Ordinal)) cancellation.Cancel();
        };

        // Act
        var result = await _viewModel.UploadAsync(new TransferRequest([folder], "/pub"), cancellation.Token);

        // Assert
        Assert.Equal(["/pub/folder/a.txt"], _ftp.Uploaded);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(Resources.ResourceManager.GetString("TransferCancelled", CultureInfo.InvariantCulture),
            _statusMessages[^1]);
        Assert.False(_viewModel.IsTransferring);
    }

    [Fact]
    public async Task UploadAsync_ASelectedFileAlreadyOnTheServer_IsSkippedWithoutWaiting()
    {
        // Arrange
        var file = CreateLocalFile("report.pdf");
        _ftp.ExistingRemoteFiles.Add("/pub/report.pdf");
        var stopwatch = Stopwatch.StartNew();

        // Act
        var result = await _viewModel.UploadAsync(new TransferRequest([file], "/pub"), CancellationToken);

        // Assert: the old code paused one second for every skipped file
        Assert.Equal(1, result.SkippedCount);
        Assert.Empty(_ftp.Uploaded);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(900), $"took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task DownloadAsync_OfARemoteFolder_CreatesLocalFoldersAndDownloadsEveryFile()
    {
        // Arrange
        _ftp.SetListing("/pub/photos", FakeFtpService.File("/pub/photos", "a.jpg", 10),
            FakeFtpService.Folder("/pub/photos", "2026"));
        _ftp.SetListing("/pub/photos/2026", FakeFtpService.File("/pub/photos/2026", "b.jpg", 20));

        // Act
        var result = await _viewModel.DownloadAsync(
            new TransferRequest([FakeFtpService.Folder("/pub", "photos")], _directory.Path), CancellationToken);

        // Assert
        Assert.Equal(2, result.SuccessCount);
        Assert.True(File.Exists(Path.Combine(_directory.Path, "photos", "a.jpg")));
        Assert.True(File.Exists(Path.Combine(_directory.Path, "photos", "2026", "b.jpg")));
    }

    [Theory]
    [InlineData(50L, 0.0, 200L, 4, 25.0)] // by bytes when sizes are known
    [InlineData(0L, 1.5, 0L, 3, 50.0)] // by file count when the server reported no sizes
    [InlineData(500L, 0.0, 200L, 4, 100.0)] // never above 100
    [InlineData(0L, 0.0, 0L, 0, 0.0)] // nothing to transfer
    public void CalculateOverall_WeighsBySizeOrFallsBackToFileCount(long doneBytes, double doneFiles, long totalBytes,
        int totalFiles, double expected)
    {
        // Act
        var progress = TransferViewModel.CalculateOverall(doneBytes, doneFiles, totalBytes, totalFiles);

        // Assert
        Assert.Equal(expected, progress, precision: 3);
    }

    private FileSystemItem CreateLocalFolder(string name, params string[] fileNames)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_directory.Path, name));
        foreach (var fileName in fileNames)
        {
            File.WriteAllText(Path.Combine(folder.FullName, fileName), fileName);
        }

        return new FileSystemItem { Name = name, FullPath = folder.FullName, IsDirectory = true };
    }

    private FileSystemItem CreateLocalFile(string name)
    {
        var path = Path.Combine(_directory.Path, name);
        File.WriteAllText(path, name);
        return new FileSystemItem { Name = name, FullPath = path };
    }
}
