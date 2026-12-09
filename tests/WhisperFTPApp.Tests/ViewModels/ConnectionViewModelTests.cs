using System.Globalization;
using System.Reactive.Linq;
using System.Security.Cryptography;
using WhisperFTPApp.Assets;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Tests.ViewModels;

public sealed class ConnectionViewModelTests : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private CertificateTrustStore _trustStore = null!;
    private FtpService _ftpService = null!;
    private SettingsService _settingsService = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync(CancellationToken);
        _trustStore = new CertificateTrustStore(_database.ContextFactory, TimeProvider.System);
        _ftpService = new FtpService(_trustStore, TimeProvider.System);
        _settingsService = new SettingsService(_database.ContextFactory, new CredentialEncryptionService(),
            _database.PathManager);
    }

    public async ValueTask DisposeAsync()
    {
        _settingsService.Dispose();
        await _ftpService.DisposeAsync();
        _database.Dispose();
    }

    [Fact]
    public void SelectedRecentConnection_WithUnreadablePassword_FillsFieldsAndAsksForPasswordWithoutConnecting()
    {
        // Arrange: LoadConnectionsAsync returns an empty password when the stored one cannot be decrypted
        using var viewModel = CreateViewModel();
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

    [Fact]
    public async Task ConnectCommand_WhenUserDeclinesUntrustedCertificate_StaysDisconnectedAndTrustsNothing()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("localhost");
        await using var server = new FakeFtpsServer(certificate);
        using var viewModel = CreateViewModel(server.Port);
        CertificateInfo? askedAbout = null;
        using var handler = viewModel.ConfirmUntrustedCertificate.RegisterHandler(interaction =>
        {
            askedAbout = interaction.Input;
            interaction.SetOutput(false);
        });

        // Act
        var connected = await viewModel.ConnectCommand.Execute();

        // Assert
        Assert.False(connected);
        Assert.False(viewModel.IsConnected);
        Assert.Equal(certificate.GetCertHashString(HashAlgorithmName.SHA256), askedAbout?.Thumbprint);
        Assert.Empty(await _trustStore.GetTrustedThumbprintsAsync("127.0.0.1", server.Port, CancellationToken));
    }

    [Fact]
    public async Task ConnectCommand_WhenUserTrustsCertificate_RemembersItAndConnects()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("localhost");
        await using var server = new FakeFtpsServer(certificate);
        using var viewModel = CreateViewModel(server.Port);
        using var handler = viewModel.ConfirmUntrustedCertificate.RegisterHandler(
            interaction => interaction.SetOutput(true));

        // Act
        var connected = await viewModel.ConnectCommand.Execute();

        // Assert
        Assert.True(connected);
        Assert.True(viewModel.IsConnected);
        Assert.Contains(certificate.GetCertHashString(HashAlgorithmName.SHA256),
            await _trustStore.GetTrustedThumbprintsAsync("127.0.0.1", server.Port, CancellationToken));
    }

    [Fact]
    public async Task ConnectCommand_WithoutDialogHandler_NeverTrustsTheCertificate()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("localhost");
        await using var server = new FakeFtpsServer(certificate);
        using var viewModel = CreateViewModel(server.Port);
        var statusMessages = new List<string>();
        viewModel.StatusChanged += (_, e) => statusMessages.Add(e.Message);

        // Act
        var connected = await viewModel.ConnectCommand.Execute();

        // Assert
        Assert.False(connected);
        Assert.Contains(Resources.ResourceManager.GetString("CertificateNotTrusted", CultureInfo.InvariantCulture),
            statusMessages);
    }

    [Fact]
    public async Task SelectedRecentConnection_WhileConnecting_IsIgnoredInsteadOfRacingTheConnect()
    {
        // Arrange: a server that accepts the socket and never greets keeps ConnectCommand running
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        using var viewModel = CreateViewModel(port);
        viewModel.EnableSsl = false;
        var connecting = viewModel.ConnectCommand.Execute().Subscribe(_ => { }, _ => { });
        using var accepted = await listener.AcceptTcpClientAsync(CancellationToken);

        // Act: picking a saved connection while the manual connect is still running
        viewModel.SelectedRecentConnection = new FtpConnectionEntity
        {
            Name = "Other",
            Address = "ftp://other.example",
            Username = "other",
            Password = "secret",
        };

        // Assert: the switch did not start, so the fields of the running connect stay as they were
        Assert.Equal("127.0.0.1", viewModel.FtpAddress);
        Assert.False(await viewModel.SwitchConnectionCommand.CanExecute.FirstAsync());
        connecting.Dispose(); // cancels the hanging connect
    }

    [Fact]
    public async Task ConnectCommand_WhileSwitchingConnections_CannotExecute()
    {
        // Arrange: the switch connects to a server that never greets, so it stays in progress
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        using var viewModel = CreateViewModel(port);
        viewModel.EnableSsl = false;

        // Act
        viewModel.SelectedRecentConnection = new FtpConnectionEntity
        {
            Name = "Silent",
            Address = "127.0.0.1",
            Username = "user",
            Password = "secret",
        };
        using var accepted = await listener.AcceptTcpClientAsync(CancellationToken);

        // Assert
        Assert.False(await viewModel.ConnectCommand.CanExecute.FirstAsync());
        Assert.True(await viewModel.SwitchConnectionCommand.IsExecuting.FirstAsync());
        await _ftpService.DisposeAsync(); // closes the hanging connection so the switch can finish
    }

    [Theory]
    [InlineData("SavedPasswordUnavailable")]
    [InlineData("CertificateNotTrusted")]
    [InlineData("CertTrustTitle")]
    [InlineData("CertTrustMessage")]
    [InlineData("CertProblemNameMismatch")]
    [InlineData("CertProblemUntrusted")]
    [InlineData("CertProblemExpired")]
    [InlineData("CertTrustButton")]
    [InlineData("CommandFailed")]
    public void NewStrings_AreTranslatedToRussian(string key)
    {
        // Act
        var english = Resources.ResourceManager.GetString(key, new CultureInfo("en"));
        var russian = Resources.ResourceManager.GetString(key, new CultureInfo("ru-RU"));

        // Assert: a missing ru-RU entry would silently fall back to the English text
        Assert.False(string.IsNullOrWhiteSpace(english));
        Assert.False(string.IsNullOrWhiteSpace(russian));
        Assert.NotEqual(english, russian);
    }

    private ConnectionViewModel CreateViewModel(int port = 21) =>
        new(_ftpService, _settingsService, _trustStore)
        {
            FtpAddress = "127.0.0.1",
            Username = "user",
            Password = "secret",
            Port = port.ToString(CultureInfo.InvariantCulture),
            EnableSsl = true,
            AllowInvalidCertificates = false,
            MaxRetries = 1,
        };
}
