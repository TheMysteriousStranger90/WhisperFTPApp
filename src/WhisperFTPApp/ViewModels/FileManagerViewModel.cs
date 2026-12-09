using System.Reactive;
using System.Globalization;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Models;
using WhisperFTPApp.Models.Transfer;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.ViewModels;

/// <summary>
/// The file manager page: connection bar, local and remote panes, transfers and the status bar.
/// </summary>
internal sealed class FileManagerViewModel : ReactiveObject, IDisposable
{
    private readonly ConnectionViewModel _connectionViewModel;
    private readonly LocalFileViewModel _localFileViewModel;
    private readonly RemoteFileViewModel _remoteFileViewModel;
    private readonly TransferViewModel _transferViewModel;

    private readonly IStatusService _status;
    private readonly ILocalizer _localizer;
    private readonly ObservableAsPropertyHelper<string> _statusMessage;
    private readonly CompositeDisposable _subscriptions = new();

    // Cancels the running upload, download or delete; set only while one runs.
    private CancellationTokenSource? _transferCancellation;

    // Connection and local files come from the container, which also disposes them. The remote pane and the
    // transfers depend on this page's session, so the page creates (and disposes) them itself.
    public FileManagerViewModel(IFtpService ftpService, ConnectionViewModel connection, LocalFileViewModel localFiles,
        IStatusService status, ILocalizer localizer)
    {
        _connectionViewModel = connection;
        _localFileViewModel = localFiles;
        _status = status;
        _localizer = localizer;

        // The status bar shows the latest message reported anywhere in the app (settings included).
        _statusMessage = status.Messages
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .ToProperty(this, x => x.StatusMessage, string.Empty);
        // File operations use the settings the session was opened with, not whatever the fields hold now.
        _remoteFileViewModel = new RemoteFileViewModel(ftpService, GetActiveConfiguration, status, localizer);
        _transferViewModel = new TransferViewModel(ftpService, GetActiveConfiguration, status, localizer);

        _connectionViewModel.ConnectionEstablished += async (_, _) =>
        {
            _remoteFileViewModel.ClearItems();
            await _remoteFileViewModel.RefreshDirectoryAsync(CancellationToken.None);
        };

        _connectionViewModel.ConnectionLost += (_, _) => { _remoteFileViewModel.ClearItems(); };

        // Upload, download and delete share the FTP session and the progress bar: only one may run at a time,
        // for its whole duration (including the listing refresh afterwards), and only while connected.
#pragma warning disable CA2000 // Completed instead of disposed (see below); a subject holds no unmanaged resources.
        var transferRunning = new BehaviorSubject<bool>(false);
#pragma warning restore CA2000
        // Completed, not disposed, with this view model: a command still finishing on another thread can push
        // IsExecuting into it afterwards, and OnNext on a disposed subject throws (it crashed the process).
        // OnNext after OnCompleted is simply ignored.
        _subscriptions.Add(Disposable.Create(transferRunning.OnCompleted));
        var canTransfer = this.WhenAnyValue(x => x.Connection.IsConnected)
            .CombineLatest(transferRunning, (connected, running) => connected && !running);

        UploadCommand = ReactiveCommand.CreateFromTask(ct => RunCancellableAsync(UploadSelectedAsync, ct), canTransfer);
        DownloadCommand = ReactiveCommand.CreateFromTask(ct => RunCancellableAsync(DownloadSelectedAsync, ct), canTransfer);
        DeleteCommand = ReactiveCommand.CreateFromTask(ct => RunCancellableAsync(DeleteSelectedAsync, ct), canTransfer);
        CancelTransferCommand = ReactiveCommand.CreateFromTask(CancelTransferAsync, transferRunning);

        _subscriptions.Add(UploadCommand.IsExecuting
            .CombineLatest(DownloadCommand.IsExecuting, DeleteCommand.IsExecuting, (u, d, r) => u || d || r)
            .Subscribe(transferRunning));

        _subscriptions.ReportErrorsTo(
            _localizer,
            status.Report,
            (UploadCommand, nameof(UploadCommand)),
            (DownloadCommand, nameof(DownloadCommand)),
            (DeleteCommand, nameof(DeleteCommand)),
            (CancelTransferCommand, nameof(CancelTransferCommand)));
    }

    public ConnectionViewModel Connection => _connectionViewModel;
    public LocalFileViewModel LocalFiles => _localFileViewModel;
    public RemoteFileViewModel RemoteFiles => _remoteFileViewModel;
    public TransferViewModel Transfer => _transferViewModel;

    public string StatusMessage => _statusMessage.Value;

    public ReactiveCommand<Unit, Unit> UploadCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelTransferCommand { get; }

    /// <summary>Yes/no questions for the user (e.g. "delete from the server?"); the view shows them as a dialog.</summary>
    public Interaction<ConfirmationRequest, bool> ConfirmAction { get; } = new();
    public ReactiveCommand<Unit, Unit> DownloadCommand { get; }
    public ReactiveCommand<Unit, Unit> DeleteCommand { get; }

    private async Task UploadSelectedAsync(CancellationToken cancellationToken = default)
    {
        List<FileSystemItem> itemsToUpload;

        if (_localFileViewModel.SelectedLocalItems.Count > 0)
        {
            itemsToUpload = _localFileViewModel.SelectedLocalItems
                .Where(i => !i.Name.Equals("..", StringComparison.Ordinal)).ToList();
        }
        else if (_localFileViewModel.SelectedLocalItem != null)
        {
            itemsToUpload = new List<FileSystemItem> { _localFileViewModel.SelectedLocalItem };
        }
        else
        {
            _status.Report(_localizer.GetString("StatusNothingToUpload"));
            return;
        }

        if (itemsToUpload.Count == 0)
        {
            _status.Report(_localizer.GetString("StatusNothingToUpload"));
            return;
        }

        var targetDirectory = _remoteFileViewModel.SelectedFtpItem?.IsDirectory == true
            ? _remoteFileViewModel.SelectedFtpItem.FullPath
            : _remoteFileViewModel.CurrentDirectory;

        var request = new TransferRequest(itemsToUpload, targetDirectory);

        await _transferViewModel.UploadAsync(request, cancellationToken).ConfigureAwait(true);

        // Also after a cancel: show what reached the server.
        await _remoteFileViewModel.RefreshDirectoryAsync(CancellationToken.None).ConfigureAwait(true);
    }

    private async Task DownloadSelectedAsync(CancellationToken cancellationToken = default)
    {
        List<FileSystemItem> itemsToDownload;

        if (_remoteFileViewModel.SelectedFtpItems.Count > 0)
        {
            itemsToDownload = _remoteFileViewModel.SelectedFtpItems.ToList();
        }
        else if (_remoteFileViewModel.SelectedFtpItem != null)
        {
            itemsToDownload = new List<FileSystemItem> { _remoteFileViewModel.SelectedFtpItem };
        }
        else
        {
            _status.Report(_localizer.GetString("StatusNothingToDownload"));
            return;
        }

        if (itemsToDownload.Count == 0)
        {
            _status.Report(_localizer.GetString("StatusNothingToDownload"));
            return;
        }

        var request = new TransferRequest(itemsToDownload, _localFileViewModel.LocalCurrentPath);

        await _transferViewModel.DownloadAsync(request, cancellationToken).ConfigureAwait(true);

        // Also after a cancel: show what reached the disk.
        await _localFileViewModel.RefreshLocalFilesAsync(CancellationToken.None).ConfigureAwait(true);
    }

    private async Task DeleteSelectedAsync(CancellationToken cancellationToken = default)
    {
        List<FileSystemItem> itemsToDelete;

        if (_remoteFileViewModel.SelectedFtpItems.Count > 0)
        {
            itemsToDelete = _remoteFileViewModel.SelectedFtpItems.ToList();
        }
        else if (_remoteFileViewModel.SelectedFtpItem != null)
        {
            itemsToDelete = new List<FileSystemItem> { _remoteFileViewModel.SelectedFtpItem };
        }
        else
        {
            _status.Report(_localizer.GetString("StatusNothingToDelete"));
            return;
        }

        if (itemsToDelete.Count == 0)
        {
            _status.Report(_localizer.GetString("StatusNothingToDelete"));
            return;
        }

        if (!await ConfirmAsync(CreateDeleteConfirmation(itemsToDelete)).ConfigureAwait(true))
        {
            _status.Report(_localizer.GetString("DeleteCancelled"));
            return;
        }

        var request = new DeleteRequest(itemsToDelete);

        await _transferViewModel.DeleteAsync(request, cancellationToken).ConfigureAwait(true);

        _remoteFileViewModel.SelectedFtpItems.Clear();
        await _remoteFileViewModel.RefreshDirectoryAsync(CancellationToken.None).ConfigureAwait(true);
    }

    private ConfirmationRequest CreateDeleteConfirmation(List<FileSystemItem> items)
    {
        var localization = _localizer;
        var names = string.Join(Environment.NewLine, items.Take(5).Select(i => $"• {i.Name}"));
        if (items.Count > 5)
        {
            names += $"{Environment.NewLine}…";
        }

        return new ConfirmationRequest(
            localization.GetString("DeleteConfirmTitle"),
            localization.Format("DeleteConfirmMessage", items.Count, names),
            localization.GetString("DeleteConfirmButton"),
            localization.GetString("CertCancelButton"));
    }

    // No dialog registered (e.g. in tests) means "no": never delete without an answer.
    private async Task<bool> ConfirmAsync(ConfirmationRequest request)
    {
        try
        {
            return await ConfirmAction.Handle(request);
        }
        catch (UnhandledInteractionException<ConfirmationRequest, bool>)
        {
            return false;
        }
    }

    private async Task RunCancellableAsync(Func<CancellationToken, Task> transfer, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _transferCancellation = cancellation;
        try
        {
            await transfer(cancellation.Token).ConfigureAwait(true);
        }
        finally
        {
            _transferCancellation = null;
        }
    }

    private async Task CancelTransferAsync()
    {
        if (_transferCancellation is { } cancellation)
        {
            await cancellation.CancelAsync().ConfigureAwait(true);
        }
    }

    private FtpConfiguration GetActiveConfiguration() =>
        _connectionViewModel.ActiveConfiguration
        ?? throw new InvalidOperationException("Not connected to an FTP server");

    public void Dispose()
    {
        _transferCancellation?.Cancel();
        _transferCancellation?.Dispose();
        _transferCancellation = null;
        _subscriptions.Dispose();
        _statusMessage.Dispose();
        _remoteFileViewModel.Dispose();

        UploadCommand.Dispose();
        CancelTransferCommand.Dispose();
        DownloadCommand.Dispose();
        DeleteCommand.Dispose();
    }
}
