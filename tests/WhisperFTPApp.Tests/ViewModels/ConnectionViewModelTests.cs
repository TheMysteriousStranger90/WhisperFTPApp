using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using WhisperFTPApp.Assets;
using WhisperFTPApp.Data;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class ConnectionViewModelTests : IAsyncLifetime
{
    private readonly TempDirectory _directory = new();
    private readonly FtpService _ftpService = new();
    private SettingsService _settingsService = null!;

    public async ValueTask InitializeAsync()
    {
        var pathManager = new TestPathManager(_directory.Path);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={pathManager.GetDatabasePath()}")
            .Options;
        var contextFactory = new PooledDbContextFactory<AppDbContext>(options);
        await using (var context = await contextFactory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
        }

        _settingsService = new SettingsService(contextFactory, new CredentialEncryptionService(), pathManager);
    }

    public ValueTask DisposeAsync()
    {
        _settingsService.Dispose();
        _ftpService.Dispose();
        _directory.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public void SelectedRecentConnection_WithUnreadablePassword_FillsFieldsAndAsksForPasswordWithoutConnecting()
    {
        // Arrange: LoadConnectionsAsync returns an empty password when the stored one cannot be decrypted
        using var viewModel = new ConnectionViewModel(_ftpService, _settingsService);
        var statusMessages = new List<string>();
        viewModel.StatusChanged += (_, e) => statusMessages.Add(e.Message);
        var connection = new FtpConnectionEntity
        {
            Name = "Home NAS",
            Address = "ftp://192.168.1.10",
            Username = "admin",
            Password = string.Empty,
        };

        // Act
        viewModel.SelectedRecentConnection = connection;

        // Assert
        Assert.Equal("ftp://192.168.1.10", viewModel.FtpAddress);
        Assert.Equal("admin", viewModel.Username);
        Assert.Empty(viewModel.Password);
        Assert.False(viewModel.IsConnected);
        var expected = Resources.ResourceManager.GetString("SavedPasswordUnavailable", CultureInfo.InvariantCulture);
        Assert.Equal(expected, Assert.Single(statusMessages));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ru-RU")]
    public void SavedPasswordUnavailable_IsTranslatedForEverySupportedLanguage(string cultureName)
    {
        // Act
        var text = Resources.ResourceManager.GetString("SavedPasswordUnavailable", new CultureInfo(cultureName));

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.NotEqual(
            Resources.ResourceManager.GetString("SavedPasswordUnavailable", new CultureInfo(cultureName == "en" ? "ru-RU" : "en")),
            text);
    }
}
