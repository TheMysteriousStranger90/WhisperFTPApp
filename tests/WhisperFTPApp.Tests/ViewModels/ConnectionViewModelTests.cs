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
    private readonly StatusService _status = new();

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
        _status.Dispose();
        await _ftpService.DisposeAsync();
        _database.Dispose();
    }

    [Fact]
    public void SelectedRecentConnection_WithUnreadablePassword_FillsFieldsAndAsksForPasswordWithoutConnecting()
    {
        // Arrange: LoadConnectionsAsync returns an empty password when the stored one cannot be decrypted
        using var viewModel = CreateViewModel();
        var statusMessages = new List<string>();
        using var messages = _status.Messages.Subscribe(statusMessages.Add);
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
        using var messages = _status.Messages.Subscribe(statusMessages.Add);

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
            Port = port,
            EnableSsl = false,
        };
        using var accepted = await listener.AcceptTcpClientAsync(CancellationToken);

        // Assert
        Assert.False(await viewModel.ConnectCommand.CanExecute.FirstAsync());
        Assert.True(await viewModel.SwitchConnectionCommand.IsExecuting.FirstAsync());
        await _ftpService.DisposeAsync(); // closes the hanging connection so the switch can finish
    }

    [Fact]
    public void SelectedRecentConnection_RestoresTheSavedConnectionOptions()
    {
        // Arrange: the empty password stops before connecting, so only the fields change
        using var viewModel = CreateViewModel();
        var connection = new FtpConnectionEntity
        {
            Name = "Old NAS",
            Address = "192.168.1.20",
            Username = "admin",
            Password = string.Empty,
            Port = 2121,
            EnableSsl = false,
            UsePassive = false,
            AllowInvalidCertificates = true,
        };

        // Act
        viewModel.SelectedRecentConnection = connection;

        // Assert: the old code kept whatever port and SSL options the fields happened to hold
        Assert.Equal("2121", viewModel.Port);
        Assert.False(viewModel.EnableSsl);
        Assert.False(viewModel.UsePassive);
        Assert.True(viewModel.AllowInvalidCertificates);
    }

    [Fact]
    public void CreateConfiguration_WithFtpsAddress_UsesImplicitTlsOnPort990()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        viewModel.FtpAddress = "ftps://ftp.example.com";
        viewModel.EnableSsl = false;

        // Act
        var configuration = viewModel.CreateConfiguration();

        // Assert: the old code turned every address into ftp://host and connected with explicit TLS on 21
        Assert.Equal("ftp.example.com", configuration.FtpAddress);
        Assert.Equal(990, configuration.Port);
        Assert.True(configuration.EnableSsl);
        Assert.True(configuration.UseImplicitTls);
    }

    [Fact]
    public void CreateConfiguration_ForAnonymousWithoutPassword_SendsTheConventionalEmail()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        viewModel.Username = "Anonymous";
        viewModel.Password = string.Empty;

        // Act
        var configuration = viewModel.CreateConfiguration();

        // Assert
        Assert.Equal("anonymous", configuration.Username);
        Assert.Equal("anonymous@example.com", configuration.Password);
    }

    [Fact]
    public void CreateConfiguration_WithInvalidPort_ThrowsTheValidatorMessage()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        viewModel.Port = "abc";

        // Act
        var error = Assert.Throws<InvalidOperationException>(() => viewModel.CreateConfiguration());

        // Assert
        Assert.Equal("Port must be between 1 and 65535", error.Message);
    }

    [Fact]
    public void CreateConfiguration_WithPortInTheAddress_UsesThatPort()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        viewModel.FtpAddress = "ftp://ftp.example.com:2121";

        // Act
        var configuration = viewModel.CreateConfiguration();

        // Assert
        Assert.Equal("ftp.example.com", configuration.FtpAddress);
        Assert.Equal(2121, configuration.Port);
        Assert.False(configuration.UseImplicitTls);
    }

    [Fact]
    public async Task ActiveConfiguration_WhenFieldsChangeAfterConnecting_KeepsTheConnectedServer()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("localhost");
        await using var server = new FakeFtpsServer(certificate);
        using var viewModel = CreateViewModel(server.Port);
        viewModel.AllowInvalidCertificates = true;
        Assert.True(await viewModel.ConnectCommand.Execute());

        // Act: the user starts typing another address while connected
        viewModel.FtpAddress = "other.example.com";
        viewModel.Port = "2121";

        // Assert: uploads and listings used to re-read the fields and target the half-typed server
        Assert.Equal("127.0.0.1", viewModel.ActiveConfiguration?.FtpAddress);
        Assert.Equal(server.Port, viewModel.ActiveConfiguration?.Port);
    }

    [Fact]
    public async Task ConnectCommand_WhenConnected_SavesTheConnectionWithItsOptions()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("localhost");
        await using var server = new FakeFtpsServer(certificate);
        using var viewModel = CreateViewModel(server.Port);
        viewModel.AllowInvalidCertificates = true;
        viewModel.UsePassive = false;

        // Act
        Assert.True(await viewModel.ConnectCommand.Execute());

        // Assert
        var saved = Assert.Single(await _settingsService.LoadConnectionsAsync(CancellationToken));
        Assert.Equal("127.0.0.1", saved.Address);
        Assert.Equal(server.Port, saved.Port);
        Assert.True(saved.EnableSsl);
        Assert.False(saved.UsePassive);
        Assert.True(saved.AllowInvalidCertificates);
    }

    [Fact]
    public async Task DisconnectCommand_ClearsTheActiveConfiguration()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("localhost");
        await using var server = new FakeFtpsServer(certificate);
        using var viewModel = CreateViewModel(server.Port);
        viewModel.AllowInvalidCertificates = true;
        Assert.True(await viewModel.ConnectCommand.Execute());

        // Act
        await viewModel.DisconnectCommand.Execute();

        // Assert
        Assert.Null(viewModel.ActiveConfiguration);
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
    [InlineData("Local")]
    [InlineData("FtpServersLabel")]
    [InlineData("ScanModeLabel")]
    [InlineData("FtpServer")]
    [InlineData("SelectedCountLabel")]
    [InlineData("SelectFolder")]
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
        new(_ftpService, _settingsService, _trustStore, TimeProvider.System, _status, new LocalizationService())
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
