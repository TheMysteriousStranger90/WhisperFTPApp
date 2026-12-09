using System.Reactive;
using System.Globalization;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Avalonia.Controls;
using ReactiveUI;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Models;
using WhisperFTPApp.Models.Transfer;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;
using WhisperFTPApp.Views;

namespace WhisperFTPApp.ViewModels;

public sealed class MainWindowViewModel : ReactiveObject, IDisposable
{
    private readonly ConnectionViewModel _connectionViewModel;
    private readonly LocalFileViewModel _localFileViewModel;
    private readonly RemoteFileViewModel _remoteFileViewModel;
    private readonly TransferViewModel _transferViewModel;

    private Control _currentView;
    private readonly Control _mainView;
    private readonly Control _settingsView;
    private readonly Control _scanView;
    private string _backgroundPath = string.Empty;
    private string _statusMessage = string.Empty;
    private readonly IDisposable _backgroundSubscription;
    private readonly SettingsWindowViewModel _settingsViewModel;
    private readonly ScanWindowViewModel _scanViewModel;
    private readonly CompositeDisposable _subscriptions = new();

    // Cancels the running upload, download or delete; set only while one runs.
    private CancellationTokenSource? _transferCancellation;

    public MainWindowViewModel(
        IFtpService ftpService,
        ISettingsService settingsService,
        IBackgroundService backgroundService,
        IWifiScannerService scannerService,
        ICertificateTrustStore certificateTrustStore,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(ftpService);
        ArgumentNullException.ThrowIfNull(settingsService);
        ArgumentNullException.ThrowIfNull(backgroundService);
        ArgumentNullException.ThrowIfNull(scannerService);

        _connectionViewModel =
            new ConnectionViewModel(ftpService, settingsService, certificateTrustStore, timeProvider);
        _localFileViewModel = new LocalFileViewModel();
        // File operations use the settings the session was opened with, not whatever the fields hold now.
        _remoteFileViewModel = new RemoteFileViewModel(ftpService, GetActiveConfiguration);
        _transferViewModel = new TransferViewModel(ftpService, GetActiveConfiguration);

        _connectionViewModel.StatusChanged += (_, e) => StatusMessage = e.Message;
        _localFileViewModel.StatusChanged += (_, e) => StatusMessage = e.Message;
        _remoteFileViewModel.StatusChanged += (_, e) => StatusMessage = e.Message;
        _transferViewModel.StatusChanged += (_, e) => StatusMessage = e.Message;

        _connectionViewModel.ConnectionEstablished += async (_, _) =>
        {
            _remoteFileViewModel.ClearItems();
            await _remoteFileViewModel.RefreshDirectoryAsync(CancellationToken.None);
        };

        _connectionViewModel.ConnectionLost += (_, _) => { _remoteFileViewModel.ClearItems(); };

        // Upload, download and delete share the FTP session and the progress bar: only one may run at a time,
        // for its whole duration (including the listing refresh afterwards), and only while connected.
        var transferRunning = new BehaviorSubject<bool>(false);
        _subscriptions.Add(transferRunning);
        var canTransfer = this.WhenAnyValue(x => x.Connection.IsConnected)
            .CombineLatest(transferRunning, (connected, running) => connected && !running);

        UploadCommand = ReactiveCommand.CreateFromTask(ct => RunCancellableAsync(UploadSelectedAsync, ct), canTransfer);
        DownloadCommand = ReactiveCommand.CreateFromTask(ct => RunCancellableAsync(DownloadSelectedAsync, ct), canTransfer);
        DeleteCommand = ReactiveCommand.CreateFromTask(ct => RunCancellableAsync(DeleteSelectedAsync, ct), canTransfer);
        CancelTransferCommand = ReactiveCommand.CreateFromTask(CancelTransferAsync, transferRunning);

        _subscriptions.Add(UploadCommand.IsExecuting
            .CombineLatest(DownloadCommand.IsExecuting, DeleteCommand.IsExecuting, (u, d, r) => u || d || r)
            .Subscribe(transferRunning));

        var localizationService = LocalizationService.Instance;

        var mainView = new MainView { DataContext = this };
        _settingsViewModel = new SettingsWindowViewModel(settingsService, backgroundService, localizationService);
        _settingsViewModel.StatusChanged += (_, e) => StatusMessage = e.Message;
        var settingsView = new SettingsView { DataContext = _settingsViewModel };
        // Kept and disposed with this view model: it subscribes to the singleton scanner's events.
        _scanViewModel = new ScanWindowViewModel(scannerService);
        var scanView = new ScanView { DataContext = _scanViewModel };

        _mainView = mainView;
        _settingsView = settingsView;
        _scanView = scanView;
        _currentView = mainView;

        ShowMainViewCommand = ReactiveCommand.Create(() =>
        {
            CurrentView = _mainView;
            return Unit.Default;
        });
        ShowSettingsCommand = ReactiveCommand.Create(() =>
        {
            CurrentView = _settingsView;
            return Unit.Default;
        });
        ShowScanViewCommand = ReactiveCommand.Create(() =>
        {
            CurrentView = _scanView;
            return Unit.Default;
        });

        _subscriptions.ReportErrorsTo(
            message => StatusMessage = message,
            (UploadCommand, nameof(UploadCommand)),
            (DownloadCommand, nameof(DownloadCommand)),
            (DeleteCommand, nameof(DeleteCommand)),
            (CancelTransferCommand, nameof(CancelTransferCommand)),
            (ShowMainViewCommand, nameof(ShowMainViewCommand)),
            (ShowSettingsCommand, nameof(ShowSettingsCommand)),
            (ShowScanViewCommand, nameof(ShowScanViewCommand)));

        BackgroundPath = backgroundService.CurrentBackground;
        // BackgroundService publishes from a thread-pool thread; Window.Background is bound to BackgroundPath.
        _backgroundSubscription = backgroundService.BackgroundChanged
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(path => BackgroundPath = path);
    }

    public ConnectionViewModel Connection => _connectionViewModel;
    public LocalFileViewModel LocalFiles => _localFileViewModel;
    public RemoteFileViewModel RemoteFiles => _remoteFileViewModel;
    public TransferViewModel Transfer => _transferViewModel;

    public string StatusMessage
    {
        get => _statusMessage;
        set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public Control CurrentView
    {
        get => _currentView;
        private set => this.RaiseAndSetIfChanged(ref _currentView, value);
    }

    public string BackgroundPath
    {
        get => _backgroundPath;
        private set => this.RaiseAndSetIfChanged(ref _backgroundPath, value);
    }

    public ReactiveCommand<Unit, Unit> UploadCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelTransferCommand { get; }

    /// <summary>Yes/no questions for the user (e.g. "delete from the server?"); the view shows them as a dialog.</summary>
    public Interaction<ConfirmationRequest, bool> ConfirmAction { get; } = new();
    public ReactiveCommand<Unit, Unit> DownloadCommand { get; }
    public ReactiveCommand<Unit, Unit> DeleteCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowMainViewCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowScanViewCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowSettingsCommand { get; }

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
            StatusMessage = "No items selected for upload";
            return;
        }

        if (itemsToUpload.Count == 0)
        {
            StatusMessage = "No items selected for upload";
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
            StatusMessage = "No items selected for download";
            return;
        }

        if (itemsToDownload.Count == 0)
        {
            StatusMessage = "No items selected for download";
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
            StatusMessage = "No items selected for deletion";
            return;
        }

        if (itemsToDelete.Count == 0)
        {
            StatusMessage = "No items selected for deletion";
            return;
        }

        if (!await ConfirmAsync(CreateDeleteConfirmation(itemsToDelete)).ConfigureAwait(true))
        {
            StatusMessage = LocalizationService.Instance.GetString("DeleteCancelled");
            return;
        }

        var request = new DeleteRequest(itemsToDelete);

        await _transferViewModel.DeleteAsync(request, cancellationToken).ConfigureAwait(true);

        _remoteFileViewModel.SelectedFtpItems.Clear();
        await _remoteFileViewModel.RefreshDirectoryAsync(CancellationToken.None).ConfigureAwait(true);
    }

    private static ConfirmationRequest CreateDeleteConfirmation(List<FileSystemItem> items)
    {
        var localization = LocalizationService.Instance;
        var names = string.Join(Environment.NewLine, items.Take(5).Select(i => $"• {i.Name}"));
        if (items.Count > 5)
        {
            names += $"{Environment.NewLine}…";
        }

        return new ConfirmationRequest(
            localization.GetString("DeleteConfirmTitle"),
            string.Format(CultureInfo.CurrentCulture, localization.GetString("DeleteConfirmMessage"), items.Count, names),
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
        _backgroundSubscription.Dispose();
        _settingsViewModel.Dispose();
        _scanViewModel.Dispose();
        _connectionViewModel.Dispose();
        _localFileViewModel.Dispose();
        _remoteFileViewModel.Dispose();

        UploadCommand.Dispose();
        CancelTransferCommand.Dispose();
        DownloadCommand.Dispose();
        DeleteCommand.Dispose();
        ShowMainViewCommand.Dispose();
        ShowScanViewCommand.Dispose();
        ShowSettingsCommand.Dispose();
    }
}
