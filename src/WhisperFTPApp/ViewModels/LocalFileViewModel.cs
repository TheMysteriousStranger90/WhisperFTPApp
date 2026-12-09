using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Events;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Helpers;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.ViewModels;

public sealed class LocalFileViewModel : ReactiveObject, IDisposable
{
    private ObservableCollection<FileSystemItem> _localItems = new();
    private ObservableCollection<DriveInfo> _availableDrives = new();
    private DriveInfo? _selectedDrive;
    private string _localCurrentPath = string.Empty;
    private FileSystemItem? _selectedLocalItem;
    private FileStats _localFileStats = FileStats.Empty;
    private readonly ObservableCollection<FileSystemItem> _selectedLocalItems = new();

    // A newer refresh cancels the one in progress, so a slow folder cannot overwrite a newer listing.
    private readonly LatestOperation _refreshes = new();
    private readonly CompositeDisposable _subscriptions = new();
    private readonly IStatusService _status;
    private readonly ILocalizer _localizer;

    public LocalFileViewModel(IStatusService status, ILocalizer localizer)
    {
        _status = status;
        _localizer = localizer;
        NavigateLocalUpCommand = ReactiveCommand.Create(NavigateLocalUp);
        RefreshLocalCommand = ReactiveCommand.CreateFromTask(RefreshLocalFilesAsync);
        NavigateToLocalDirectoryCommand = ReactiveCommand.Create<FileSystemItem>(NavigateToLocalDirectory);
        BrowseCommand = ReactiveCommand.CreateFromTask(BrowseFilesAsync);

        _subscriptions.ReportErrorsTo(
            _localizer,
            message => _status.Report(message),
            (NavigateLocalUpCommand, nameof(NavigateLocalUpCommand)),
            (RefreshLocalCommand, nameof(RefreshLocalCommand)),
            (NavigateToLocalDirectoryCommand, nameof(NavigateToLocalDirectoryCommand)),
            (BrowseCommand, nameof(BrowseCommand)));

        InitializeLocalNavigation();
    }

    public ObservableCollection<FileSystemItem> LocalItems
    {
        get => _localItems;
        private set => this.RaiseAndSetIfChanged(ref _localItems, value);
    }

    public ObservableCollection<DriveInfo> AvailableDrives
    {
        get => _availableDrives;
        private set => this.RaiseAndSetIfChanged(ref _availableDrives, value);
    }

    public DriveInfo? SelectedDrive
    {
        get => _selectedDrive;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedDrive, value);
            if (value != null)
            {
                // No DriveInfo.IsReady here: on a network or optical drive it can block the UI for seconds.
                // A drive that is not ready is reported by the background refresh.
                LocalCurrentPath = value.RootDirectory.FullName;
                _status.Report(_localizer.Format("StatusDriveSelected", value.Name));
                _ = RefreshLocalFilesAsync(CancellationToken.None);
            }
        }
    }

    public string LocalCurrentPath
    {
        get => _localCurrentPath;
        set => this.RaiseAndSetIfChanged(ref _localCurrentPath, value);
    }

    public FileSystemItem? SelectedLocalItem
    {
        get => _selectedLocalItem;
        set
        {
            // Selecting only selects (so folders can be chosen for upload); double-click opens a folder.
            this.RaiseAndSetIfChanged(ref _selectedLocalItem, value);
            UpdateLocalStats();
        }
    }

    public FileStats LocalFileStats
    {
        get => _localFileStats;
        private set => this.RaiseAndSetIfChanged(ref _localFileStats, value);
    }

    public ObservableCollection<FileSystemItem> SelectedLocalItems => _selectedLocalItems;

    public ReactiveCommand<Unit, Unit> NavigateLocalUpCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshLocalCommand { get; }
    public ReactiveCommand<FileSystemItem, Unit> NavigateToLocalDirectoryCommand { get; }
    public ReactiveCommand<Unit, Unit> BrowseCommand { get; }

    /// <summary>
    /// Asks the user for a folder; the input is the dialog title, the output the chosen path or null.
    /// The view shows the system folder picker; without a handler nothing is picked.
    /// </summary>
    public Interaction<string, string?> PickFolder { get; } = new();

    private void InitializeLocalNavigation()
    {
        AvailableDrives = new ObservableCollection<DriveInfo>(DriveInfo.GetDrives());
        LocalItems = new ObservableCollection<FileSystemItem>();
        SelectedDrive = AvailableDrives.FirstOrDefault();
    }

    private void NavigateToLocalDirectory(FileSystemItem? item)
    {
        if (item == null || !item.IsDirectory) return;
        LocalCurrentPath = item.FullPath;
        _ = RefreshLocalFilesAsync(CancellationToken.None);
    }

    private void NavigateToLocalDirectory(string path)
    {
        LocalCurrentPath = path;
        _ = RefreshLocalFilesAsync(CancellationToken.None);
    }

    private void NavigateLocalUp()
    {
        // Empty when no drive is selected yet; Directory.GetParent("") throws ArgumentException.
        if (string.IsNullOrWhiteSpace(LocalCurrentPath))
        {
            return;
        }

        var parent = Directory.GetParent(LocalCurrentPath);
        if (parent != null)
        {
            NavigateToLocalDirectory(parent.FullName);
        }
    }

    private async Task BrowseFilesAsync(CancellationToken cancellationToken)
    {
        string? selectedPath;
        try
        {
            selectedPath = await PickFolder.Handle(_localizer.GetString("SelectFolder"));
        }
        catch (UnhandledInteractionException<string, string?>)
        {
            return;
        }

        if (!string.IsNullOrEmpty(selectedPath))
        {
            LocalCurrentPath = selectedPath;
            await RefreshLocalFilesAsync(cancellationToken);
        }
    }

    public async Task RefreshLocalFilesAsync(CancellationToken cancellationToken = default)
    {
        var path = LocalCurrentPath;
        var refresh = await _refreshes.BeginAsync(cancellationToken);

        try
        {
            // Disk I/O off the UI thread; the continuation updates bound properties on the UI thread.
            var items = await Task.Run(() => LocalDirectoryReader.Read(path, refresh.Token), refresh.Token);

            // The read may have finished just as a newer refresh started: its result must not win.
            refresh.Token.ThrowIfCancellationRequested();

            LocalItems = new ObservableCollection<FileSystemItem>(items);
            ClearSelection();
            UpdateLocalStats();
            _status.Report(_localizer.Format("StatusLocalLoaded", items.Count, path));
        }
        catch (OperationCanceledException) when (refresh.IsCancellationRequested)
        {
            // Superseded by a newer refresh (or cancelled by the caller): keep what is shown.
        }
        catch (UnauthorizedAccessException ex)
        {
            _status.Report(_localizer.Format("StatusAccessDenied", ex.Message));
            StaticFileLogger.LogError($"Access denied: {ex.Message}");
            LocalItems = new ObservableCollection<FileSystemItem>();
        }
        catch (Exception ex)
        {
            _status.Report(_localizer.Format("StatusLocalFolderError", ex.Message));
            StaticFileLogger.LogError($"Error accessing directory: {ex.Message}");
            LocalItems = new ObservableCollection<FileSystemItem>();
        }
        finally
        {
            _refreshes.End(refresh);
        }
    }

    // The old selection belongs to the previous listing; uploading it would send files the user no longer sees.
    private void ClearSelection()
    {
        _selectedLocalItems.Clear();
        SelectedLocalItem = null;
    }

    private void UpdateLocalStats() => LocalFileStats = FileStats.From(LocalItems, SelectedLocalItem);

    public void Dispose()
    {
        _subscriptions.Dispose();
        _refreshes.Dispose();
        NavigateLocalUpCommand.Dispose();
        RefreshLocalCommand.Dispose();
        NavigateToLocalDirectoryCommand.Dispose();
        BrowseCommand.Dispose();
    }
}
