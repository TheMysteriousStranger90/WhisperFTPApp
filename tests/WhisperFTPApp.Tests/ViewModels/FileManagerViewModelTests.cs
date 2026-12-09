using System.Globalization;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using WhisperFTPApp.Assets;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

/// <summary>
/// The file manager page without a window: the FTP server is a fake, saved connections use a real SQLite file.
/// Before the shell was split off, this view model built its own views and could not be created in a test.
/// </summary>
public sealed class FileManagerViewModelTests : IAsyncLifetime
{
    private readonly TempDirectory _directory = new();
    private readonly FakeFtpService _ftp = new();
    private readonly StatusService _status = new();
    private TestDatabase _database = null!;
    private SettingsService _settings = null!;
    private ConnectionViewModel _connection = null!;
    private LocalFileViewModel _localFiles = null!;
    private FileManagerViewModel _viewModel = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(CancellationToken);
        _settings = new SettingsService(_database.ContextFactory, new CredentialEncryptionService(),
            _database.PathManager);
        _connection = new ConnectionViewModel(_ftp, _settings,
            new CertificateTrustStore(_database.ContextFactory, TimeProvider.System), TimeProvider.System, _status, new LocalizationService())
        {
            FtpAddress = "127.0.0.1",
            Username = "user",
            Password = "secret",
        };
        _localFiles = new LocalFileViewModel(_status, new LocalizationService());
        _viewModel = new FileManagerViewModel(_ftp, _connection, _localFiles, _status, new LocalizationService());

        // The remote pane lists "/" after connecting and after every operation.
        _ftp.SetListing("/", FakeFtpService.File("/", "report.pdf", 10));
        Assert.True(await _viewModel.Connection.ConnectCommand.Execute());
    }

    public ValueTask DisposeAsync()
    {
        _viewModel.Dispose();
        _connection.Dispose();
        _localFiles.Dispose();
        _settings.Dispose();
        _database.Dispose();
        _directory.Dispose();
        _status.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task DeleteCommand_WhenTheUserDeclines_DeletesNothing()
    {
        // Arrange
        SelectRemote("report.pdf");
        using var handler = _viewModel.ConfirmAction.RegisterHandler(interaction => interaction.SetOutput(false));

        // Act
        await _viewModel.DeleteCommand.Execute();

        // Assert
        Assert.Empty(_ftp.Deleted);
        Assert.Equal(GetString("DeleteCancelled"), _viewModel.StatusMessage);
    }

    [Fact]
    public void StatusMessage_ShowsTheLatestMessageReportedAnywhere()
    {
        // Act: the settings page, for one, reports through the same service
        _status.Report("Background changed");

        // Assert
        Assert.Equal("Background changed", _viewModel.StatusMessage);
    }

    [Fact]
    public async Task DeleteCommand_WithoutADialog_DeletesNothing()
    {
        // Arrange: no view registered a handler, so nobody could have said yes
        SelectRemote("report.pdf");

        // Act
        await _viewModel.DeleteCommand.Execute();

        // Assert
        Assert.Empty(_ftp.Deleted);
    }

    [Fact]
    public async Task DeleteCommand_WhenTheUserConfirms_AsksAboutTheSelectedItemsAndDeletesThem()
    {
        // Arrange
        SelectRemote("report.pdf");
        ConfirmationRequest? asked = null;
        using var handler = _viewModel.ConfirmAction.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(true);
        });

        // Act
        await _viewModel.DeleteCommand.Execute();

        // Assert
        Assert.Contains("report.pdf", asked?.Message, StringComparison.Ordinal);
        Assert.Equal(["/report.pdf"], _ftp.Deleted);
    }

    [Fact]
    public async Task CancelTransferCommand_DuringAnUpload_StopsItAndSaysSo()
    {
        // Arrange: three files; the user presses Cancel while the second is being sent
        foreach (var name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            await File.WriteAllTextAsync(Path.Combine(_directory.Path, name), name, CancellationToken);
        }

        _viewModel.LocalFiles.LocalCurrentPath = _directory.Path;
        await _viewModel.LocalFiles.RefreshLocalFilesAsync(CancellationToken);
        foreach (var item in _viewModel.LocalFiles.LocalItems.Where(i => !i.IsDirectory && i.Name != ".."))
        {
            _viewModel.LocalFiles.SelectedLocalItems.Add(item);
        }

        var statusMessages = new List<string>();
        using var messages = _status.Messages.Subscribe(statusMessages.Add);
        _ftp.BeforeTransfer = path =>
        {
            if (path.EndsWith("b.txt", StringComparison.Ordinal))
            {
                _viewModel.CancelTransferCommand.Execute().Subscribe();
            }
        };

        // Act
        await _viewModel.UploadCommand.Execute();

        // Assert
        Assert.Equal(["/a.txt"], _ftp.Uploaded);
        Assert.Contains(GetString("TransferCancelled"), statusMessages);
        // ReactiveUI 28 delivers IsExecuting through its scheduler, so the command may become unavailable a moment
        // after Execute completes: wait for it rather than reading the first value.
        await _viewModel.CancelTransferCommand.CanExecute.FirstAsync(canCancel => !canCancel)
            .ToTask(CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken);
    }

    private void SelectRemote(string name)
    {
        var item = _viewModel.RemoteFiles.FtpItems.Single(i => i.Name == name);
        _viewModel.RemoteFiles.SelectedFtpItems.Add(item);
    }

    private static string? GetString(string key) =>
        Resources.ResourceManager.GetString(key, CultureInfo.InvariantCulture);
}
