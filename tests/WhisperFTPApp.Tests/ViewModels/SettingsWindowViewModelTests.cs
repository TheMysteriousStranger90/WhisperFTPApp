using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class SettingsWindowViewModelTests : IAsyncLifetime
{
    private readonly FakeLocalizer _localizer = new();
    private readonly StatusService _status = new();
    private TestDatabase _database = null!;
    private SettingsService _settings = null!;
    private BackgroundService _background = null!;
    private SettingsWindowViewModel _viewModel = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(CancellationToken);
        _settings = new SettingsService(_database.ContextFactory, new CredentialEncryptionService(),
            _database.PathManager);
        _background = new BackgroundService(_settings);
        _viewModel = new SettingsWindowViewModel(_settings, _background, _localizer, _status);
    }

    public ValueTask DisposeAsync()
    {
        _viewModel.Dispose();
        _background.Dispose();
        _settings.Dispose();
        _database.Dispose();
        _status.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task SelectedLanguage_WhenChanged_SwitchesAndSavesTheLanguage()
    {
        // Arrange
        var changed = _viewModel.ChangeLanguageCommand.FirstAsync().ToTask(CancellationToken);

        // Act
        _viewModel.SelectedLanguage = _viewModel.AvailableLanguages.Single(l => l.Name == "ru-RU");
        await changed.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken);

        // Assert
        Assert.Equal(["ru-RU"], _localizer.LanguagesSet);
        Assert.Equal("ru-RU", await _settings.LoadLanguageSettingAsync(CancellationToken));
    }

    [Fact]
    public void SelectedLanguage_SetToTheCurrentLanguageAgain_DoesNothing()
    {
        // Act: a view re-attaching pushes its selection back; the old setter switched and saved every time
        _viewModel.SelectedLanguage = _viewModel.AvailableLanguages.Single(l => l.Name == "en");

        // Assert
        Assert.Empty(_localizer.LanguagesSet);
    }

    [Fact]
    public async Task SelectedBackground_WhenChanged_AppliesTheBackground()
    {
        // Arrange
        var background = _viewModel.BackgroundSettings.AvailableBackgrounds
            .First(path => path != _viewModel.SelectedBackground);
        var changed = _viewModel.ChangeBackgroundCommand.FirstAsync().ToTask(CancellationToken);

        // Act
        _viewModel.SelectedBackground = background;
        await changed.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken);

        // Assert
        Assert.Equal(background, _background.CurrentBackground);
    }
}
