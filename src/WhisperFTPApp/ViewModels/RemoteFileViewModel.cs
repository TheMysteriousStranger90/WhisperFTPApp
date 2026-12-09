using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using ReactiveUI;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Events;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;
using WhisperFTPApp.Models.Navigations;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.ViewModels;

public sealed class RemoteFileViewModel : ReactiveObject, IDisposable
{
    private readonly IFtpService _ftpService;
    private readonly Func<FtpConfiguration> _configurationFactory;
    private readonly CompositeDisposable _subscriptions = new();

    // The listing in progress; a newer refresh cancels it so two listings never fill the list together.
    private CancellationTokenSource? _refreshCancellation;

    private readonly ObservableCollection<FileSystemItem> _ftpItems = new();
    private string _currentDirectory = "/";
    private FileSystemItem? _selectedFtpItem;
    private FileStats _remoteFileStats = new();
    private bool _isTransferring;
    private double _transferProgress;
    private readonly ObservableCollection<BreadcrumbItem> _breadcrumbs = new();
    private readonly ObservableCollection<FileSystemItem> _selectedFtpItems = new();

    public RemoteFileViewModel(IFtpService ftpService, Func<FtpConfiguration> configurationFactory)
    {
        _ftpService = ftpService;
        _configurationFactory = configurationFactory;

        // One command for every breadcrumb; the clicked crumb passes its path as the parameter.
        NavigateToPathCommand = ReactiveCommand.CreateFromTask<string>(NavigateToPathAsync);
        NavigateUpCommand = ReactiveCommand.CreateFromTask(NavigateUpAsync);
        NavigateToFolderCommand = ReactiveCommand.CreateFromTask<FileSystemItem>(NavigateToFolderAsync);
        RefreshCommand = ReactiveCommand.CreateFromTask(RefreshDirectoryAsync);

        _subscriptions.ReportErrorsTo(
            message => StatusChanged?.Invoke(this, new StatusChangedEventArgs(message)),
            (NavigateToPathCommand, nameof(NavigateToPathCommand)),
            (NavigateUpCommand, nameof(NavigateUpCommand)),
            (NavigateToFolderCommand, nameof(NavigateToFolderCommand)),
            (RefreshCommand, nameof(RefreshCommand)));
    }

    public ObservableCollection<FileSystemItem> FtpItems => _ftpItems;

    public string CurrentDirectory
    {
        get => _currentDirectory;
        set => this.RaiseAndSetIfChanged(ref _currentDirectory, value);
    }

    public FileSystemItem? SelectedFtpItem
    {
        get => _selectedFtpItem;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedFtpItem, value);
            UpdateRemoteStats();
        }
    }

    public FileStats RemoteFileStats
    {
        get => _remoteFileStats;
        set => this.RaiseAndSetIfChanged(ref _remoteFileStats, value);
    }

    public bool IsTransferring
    {
        get => _isTransferring;
        set => this.RaiseAndSetIfChanged(ref _isTransferring, value);
    }

    public double TransferProgress
    {
        get => _transferProgress;
        set => this.RaiseAndSetIfChanged(ref _transferProgress, value);
    }

    public ObservableCollection<BreadcrumbItem> Breadcrumbs => _breadcrumbs;
    public ObservableCollection<FileSystemItem> SelectedFtpItems => _selectedFtpItems;

    public ReactiveCommand<string, Unit> NavigateToPathCommand { get; }
    public ReactiveCommand<Unit, Unit> NavigateUpCommand { get; }
    public ReactiveCommand<FileSystemItem, Unit> NavigateToFolderCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }

    public event EventHandler<StatusChangedEventArgs>? StatusChanged;

    public void ClearItems()
    {
        ClearSelection();
        _ftpItems.Clear();
        UpdateRemoteStats();
    }

    public async Task RefreshDirectoryAsync(CancellationToken cancellationToken = default)
    {
        var path = CurrentDirectory;
        var previous = _refreshCancellation;
        var refresh = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _refreshCancellation = refresh;

        if (previous is not null)
        {
            await previous.CancelAsync();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(refresh.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        try
        {
            IsTransferring = true;
            TransferProgress = 0;
            StatusChanged?.Invoke(this, new StatusChangedEventArgs("Refreshing directory..."));

            var configuration = _configurationFactory();
            var items = (await _ftpService.ListDirectoryAsync(configuration, path, timeout.Token)).ToList();

            // A newer refresh may have started while this listing was on the wire: its result must not win.
            refresh.Token.ThrowIfCancellationRequested();

            ClearSelection();
            _ftpItems.Clear();
            foreach (var item in items)
            {
                _ftpItems.Add(item);
            }

            StatusChanged?.Invoke(this, new StatusChangedEventArgs($"Directory refreshed ({items.Count} items)"));
            UpdateRemoteStats();
        }
        catch (OperationCanceledException) when (refresh.IsCancellationRequested)
        {
            // Superseded by a newer refresh, or cancelled by the caller: keep what is shown.
        }
        catch (OperationCanceledException)
        {
            StatusChanged?.Invoke(this, new StatusChangedEventArgs("Refresh timeout - server response too slow"));
            _ftpItems.Clear();
            UpdateRemoteStats();
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(this, new StatusChangedEventArgs($"Refresh failed: {ex.Message}"));
            _ftpItems.Clear();
            UpdateRemoteStats();
        }
        finally
        {
            // Only the latest refresh clears the busy flag; an older one finishing late must not.
            if (ReferenceEquals(_refreshCancellation, refresh))
            {
                _refreshCancellation = null;
                IsTransferring = false;
                TransferProgress = 0;
            }

            refresh.Dispose();
        }
    }

    private async Task NavigateUpAsync(CancellationToken cancellationToken = default)
    {
        if (CurrentDirectory == "/") return;
        CurrentDirectory = Path.GetDirectoryName(CurrentDirectory)?.Replace('\\', '/') ?? "/";
        UpdateBreadcrumbs();
        await RefreshDirectoryAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task NavigateToFolderAsync(FileSystemItem? item, CancellationToken cancellationToken = default)
    {
        try
        {
            if (item == null)
            {
                StaticFileLogger.LogError("Navigation attempted with null item");
                return;
            }

            if (!item.IsDirectory)
            {
                StaticFileLogger.LogInformation($"Skipping navigation for non-directory item: {item.Name}");
                return;
            }

            StaticFileLogger.LogInformation($"Navigating to: {item.FullPath}");
            CurrentDirectory = item.FullPath;
            UpdateBreadcrumbs();
            await RefreshDirectoryAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StaticFileLogger.LogError($"Navigation failed: {ex.Message}");
            StatusChanged?.Invoke(this, new StatusChangedEventArgs($"Navigation failed: {ex.Message}"));
        }
    }

    private async Task NavigateToPathAsync(string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(path)) return;

        CurrentDirectory = path;
        UpdateBreadcrumbs();
        await RefreshDirectoryAsync(cancellationToken).ConfigureAwait(true);
    }

    private void UpdateBreadcrumbs()
    {
        _breadcrumbs.Clear();
        var parts = CurrentDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var path = "/";
        _breadcrumbs.Add(new BreadcrumbItem(path, "Root"));

        foreach (var part in parts)
        {
            path = Path.Combine(path, part).Replace('\\', '/');
            _breadcrumbs.Add(new BreadcrumbItem(path, part));
        }
    }

    // The old selection belongs to the previous listing; downloading or deleting it would act on hidden items.
    private void ClearSelection()
    {
        _selectedFtpItems.Clear();
        SelectedFtpItem = null;
    }

    private void UpdateRemoteStats()
    {
        RemoteFileStats = new FileStats
        {
            TotalItems = FtpItems.Count,
            TotalSize = FtpItems.Sum(f => f.Size),
            SelectedItems = SelectedFtpItem != null ? 1 : 0,
            SelectedSize = SelectedFtpItem?.Size ?? 0
        };
    }

    public void Dispose()
    {
        _refreshCancellation?.Cancel();
        _refreshCancellation?.Dispose();
        _refreshCancellation = null;
        _subscriptions.Dispose();
        NavigateToPathCommand.Dispose();
        NavigateUpCommand.Dispose();
        NavigateToFolderCommand.Dispose();
        RefreshCommand.Dispose();
    }
}
