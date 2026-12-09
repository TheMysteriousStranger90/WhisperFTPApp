using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.ViewModels;

/// <summary>
/// The window shell: which page is shown and the window background. Pages are view models;
/// <see cref="ViewLocator"/> turns the current one into its view, so no view model builds views.
/// </summary>
internal sealed class MainWindowViewModel : ReactiveObject, IDisposable
{
    private readonly CompositeDisposable _subscriptions = new();
    private ReactiveObject _currentPage;
    private string _backgroundPath;

    // Classic constructor: the commands below capture this instance, which an initializer cannot do.
    public MainWindowViewModel(
        FileManagerViewModel fileManager,
        ScanWindowViewModel scan,
        SettingsWindowViewModel settings,
        IBackgroundService backgroundService,
        IStatusService status,
        ILocalizer localizer)
    {
        FileManager = fileManager;
        Scan = scan;
        Settings = settings;
        _currentPage = fileManager;

        ShowMainViewCommand = ReactiveCommand.Create(() => { CurrentPage = FileManager; });
        ShowScanViewCommand = ReactiveCommand.Create(() => { CurrentPage = Scan; });
        ShowSettingsCommand = ReactiveCommand.Create(() => { CurrentPage = Settings; });

        _subscriptions.ReportErrorsTo(
            localizer,
            status.Report,
            (ShowMainViewCommand, nameof(ShowMainViewCommand)),
            (ShowScanViewCommand, nameof(ShowScanViewCommand)),
            (ShowSettingsCommand, nameof(ShowSettingsCommand)));

        _backgroundPath = backgroundService.CurrentBackground;
        // BackgroundService publishes from a thread-pool thread; Window.Background is bound to BackgroundPath.
        _subscriptions.Add(backgroundService.BackgroundChanged
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(path => BackgroundPath = path));
    }

    public FileManagerViewModel FileManager { get; }
    public ScanWindowViewModel Scan { get; }
    public SettingsWindowViewModel Settings { get; }

    /// <summary>The page shown next to the navigation bar: one of the page view models above.</summary>
    public ReactiveObject CurrentPage
    {
        get => _currentPage;
        private set => this.RaiseAndSetIfChanged(ref _currentPage, value);
    }

    public string BackgroundPath
    {
        get => _backgroundPath;
        private set => this.RaiseAndSetIfChanged(ref _backgroundPath, value);
    }

    public ReactiveCommand<Unit, Unit> ShowMainViewCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowScanViewCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowSettingsCommand { get; }

    // The pages come from the container, which disposes them; the shell only disposes what it created.
    public void Dispose()
    {
        _subscriptions.Dispose();
        ShowMainViewCommand.Dispose();
        ShowScanViewCommand.Dispose();
        ShowSettingsCommand.Dispose();
    }
}
