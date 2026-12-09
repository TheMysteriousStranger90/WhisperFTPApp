using WhisperFTPApp.Configurations;
using WhisperFTPApp.Helpers;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Tests.Helpers;

public sealed class TransferPlannerTests : IDisposable
{
    private static readonly FtpConfiguration Configuration = new()
    {
        FtpAddress = "127.0.0.1",
        Username = "user",
        Password = "secret",
    };

    private readonly TempDirectory _directory = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void PlanUpload_WithANestedFolder_CreatesParentsFirstAndListsEveryFile()
    {
        // Arrange
        var photos = Directory.CreateDirectory(Path.Combine(_directory.Path, "photos"));
        var year = photos.CreateSubdirectory("2026");
        File.WriteAllText(Path.Combine(photos.FullName, "a.jpg"), "12345");
        File.WriteAllText(Path.Combine(year.FullName, "b.jpg"), "123");
        var notes = Path.Combine(_directory.Path, "notes.txt");
        File.WriteAllText(notes, "1");
        FileSystemItem[] selection =
        [
            new() { Name = "photos", FullPath = photos.FullName, IsDirectory = true },
            new() { Name = "notes.txt", FullPath = notes },
        ];

        // Act
        var plan = TransferPlanner.PlanUpload(selection, "/pub", CancellationToken);

        // Assert
        Assert.Equal(["/pub/photos", "/pub/photos/2026"], plan.Directories);
        Assert.Equal(
            [("photos/a.jpg", "/pub/photos/a.jpg", false), ("photos/2026/b.jpg", "/pub/photos/2026/b.jpg", false),
             ("notes.txt", "/pub/notes.txt", true)],
            plan.Files.Select(f => (f.DisplayName, f.Target, f.IsSelectedItem)));
        Assert.Equal(9, plan.TotalBytes);
        Assert.Empty(plan.Failures);
    }

    [Fact]
    public async Task PlanDownloadAsync_WithNestedRemoteFolders_ListsLocalFoldersAndFiles()
    {
        // Arrange
        var ftp = new FakeFtpService();
        ftp.SetListing("/pub/photos", FakeFtpService.File("/pub/photos", "a.jpg", 100),
            FakeFtpService.Folder("/pub/photos", "2026"));
        ftp.SetListing("/pub/photos/2026", FakeFtpService.File("/pub/photos/2026", "b.jpg", 50));

        // Act
        var plan = await TransferPlanner.PlanDownloadAsync(ftp, Configuration,
            [FakeFtpService.Folder("/pub", "photos")], _directory.Path, CancellationToken);

        // Assert
        Assert.Equal(
            [Path.Combine(_directory.Path, "photos"), Path.Combine(_directory.Path, "photos", "2026")],
            plan.Directories);
        Assert.Equal(["photos/a.jpg", "photos/2026/b.jpg"], plan.Files.Select(f => f.DisplayName));
        Assert.Equal(Path.Combine(_directory.Path, "photos", "2026", "b.jpg"), plan.Files[1].Target);
        Assert.Equal(150, plan.TotalBytes);
    }

    [Fact]
    public async Task PlanDownloadAsync_WhenASubfolderCannotBeListed_RecordsItAndPlansTheRest()
    {
        // Arrange
        var ftp = new FakeFtpService();
        ftp.SetListing("/pub", FakeFtpService.File("/pub", "readme.txt", 10), FakeFtpService.Folder("/pub", "private"));
        ftp.FailListing("/pub/private");

        // Act
        var plan = await TransferPlanner.PlanDownloadAsync(ftp, Configuration,
            [FakeFtpService.Folder("/", "pub")], _directory.Path, CancellationToken);

        // Assert
        Assert.Equal(["pub/readme.txt"], plan.Files.Select(f => f.DisplayName));
        Assert.Equal("pub/private", Assert.Single(plan.Failures).DisplayName);
    }

    [Theory]
    [InlineData("/pub", "a.txt", "/pub/a.txt")]
    [InlineData("/pub/", "a.txt", "/pub/a.txt")]
    [InlineData("/", "a.txt", "/a.txt")]
    [InlineData("", "a.txt", "/a.txt")]
    public void RemotePath_Combine_AlwaysUsesForwardSlashes(string directory, string name, string expected)
    {
        // Act
        var path = RemotePath.Combine(directory, name);

        // Assert
        Assert.Equal(expected, path);
    }
}
