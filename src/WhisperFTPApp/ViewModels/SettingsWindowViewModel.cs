using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Services.Interfaces;
using WhisperFTPApp.Settings;

namespace WhisperFTPApp.ViewModels;

internal sealed class SettingsWindowViewModel : ReactiveObject, IDisposable
{
    private readonly CompositeDisposable _subscriptions = new();
    private readonly ILocalizer _localizer;
    private readonly IBackgroundService _backgroundService;
    private readonly ISettingsService _settingsService;
    private CultureInfo _selectedLanguage;
    private string _selectedBackground;

    // Classic constructor: the commands and subscriptions below capture this instance.
    public SettingsWindowViewModel(
        ISettingsService settingsService,
        IBackgroundService backgroundService,
        ILocalizer localizer,
        IStatusService status)
    {
        _settingsService = settingsService;
        _backgroundService = backgroundService;
        _localizer = localizer;
        _selectedBackground = backgroundService.CurrentBackground;

        AvailableLanguages =
        [
            new CultureInfo("en"),
            new CultureInfo("ru-RU")
        ];
        _selectedLanguage = AvailableLanguages.FirstOrDefault(l => l.Name == localizer.CurrentCulture.Name)
                            ?? AvailableLanguages[0];

        OpenLogFolderCommand = ReactiveCommand.Create(OpenLogFolder);
        ChangeLanguageCommand = ReactiveCommand.CreateFromTask<CultureInfo>(ChangeLanguageAsync);
        ChangeBackgroundCommand = ReactiveCommand.CreateFromTask<string>(ChangeBackgroundAsync);

        // Picking an item runs a command (errors are reported, nothing is fire-and-forget). Only real changes
        // count: a view re-attaching and pushing the same selection back does not switch or save again.
        _subscriptions.Add(this.WhenAnyValue(x => x.SelectedLanguage)
            .Skip(1)
            .WhereNotNull()
            .DistinctUntilChanged()
            .InvokeCommand(ChangeLanguageCommand));
        _subscriptions.Add(this.WhenAnyValue(x => x.SelectedBackground)
            .Skip(1)
            .Where(path => !string.IsNullOrEmpty(path))
            .DistinctUntilChanged()
            .InvokeCommand(ChangeBackgroundCommand));

        _subscriptions.ReportErrorsTo(
            localizer,
            status.Report,
            (OpenLogFolderCommand, nameof(OpenLogFolderCommand)),
            (ChangeLanguageCommand, nameof(ChangeLanguageCommand)),
            (ChangeBackgroundCommand, nameof(ChangeBackgroundCommand)));
    }

    public ObservableCollection<CultureInfo> AvailableLanguages { get; }

    public CultureInfo SelectedLanguage
    {
        get => _selectedLanguage;
        set => this.RaiseAndSetIfChanged(ref _selectedLanguage, value);
    }

    public static string LogFilePath => StaticFileLogger.LogFolderPath;

    public BackgroundSettings BackgroundSettings { get; } = new();

    public string SelectedBackground
    {
        get => _selectedBackground;
        set => this.RaiseAndSetIfChanged(ref _selectedBackground, value);
    }

    public ReactiveCommand<Unit, Unit> OpenLogFolderCommand { get; }
    public ReactiveCommand<CultureInfo, Unit> ChangeLanguageCommand { get; }
    public ReactiveCommand<string, Unit> ChangeBackgroundCommand { get; }

    // The language applies at once; saving it only matters for the next start.
    private async Task ChangeLanguageAsync(CultureInfo language, CancellationToken cancellationToken)
    {
        _localizer.SetLanguage(language.Name);
        await _settingsService.SaveLanguageSettingAsync(language.Name, cancellationToken);
    }

    private Task ChangeBackgroundAsync(string path, CancellationToken cancellationToken) =>
        _backgroundService.ChangeBackgroundAsync(path, cancellationToken);

    private static void OpenLogFolder()
    {
        var path = LogFilePath;
        if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
        {
            // Process.Start can throw (e.g. Win32Exception when no file manager is registered);
            // ThrownExceptions reports it instead of crashing the app.
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
                Verb = "open"
            })?.Dispose();
            StaticFileLogger.LogInformation("Log folder opened by user");
        }
    }

    public void Dispose()
    {
        _subscriptions.Dispose();
        OpenLogFolderCommand.Dispose();
        ChangeLanguageCommand.Dispose();
        ChangeBackgroundCommand.Dispose();
    }
}
