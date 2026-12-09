using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Enums;
using WhisperFTPApp.Events;
using WhisperFTPApp.Extensions;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;
using WhisperFTPApp.Validation;
using ParsedFtpAddress = WhisperFTPApp.Helpers.FtpAddress;

namespace WhisperFTPApp.ViewModels;

public sealed class ConnectionViewModel : ReactiveObject, IDisposable
{
    private readonly IFtpService _ftpService;
    private readonly ISettingsService _settingsService;
    private readonly ICertificateTrustStore _certificateTrustStore;
    private readonly TimeProvider _timeProvider;
    private readonly IStatusService _status;
    private readonly ILocalizer _localizer;
    private readonly CompositeDisposable _subscriptions = new();

    private string _ftpAddress = string.Empty;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _port = AppConstants.DefaultFtpPort.ToString(CultureInfo.InvariantCulture);
    private bool _isConnected;
    private int _timeout = AppConstants.DefaultTimeout;
    private int _readWriteTimeout = AppConstants.DefaultReadWriteTimeout;
    private bool _enableSsl = true;
    private bool _usePassive = true;
    private int _bufferSize = AppConstants.DefaultBufferSize;
    private int _maxRetries = AppConstants.DefaultMaxRetries;
    private int _retryDelay = AppConstants.DefaultRetryDelay;
    private FtpConnectionEntity? _selectedRecentConnection;
    private readonly ObservableCollection<FtpConnectionEntity> _recentConnections = new();
    private bool _allowInvalidCertificates;
    private ActiveConnection? _activeConnection;

    // Passwords stay plain in memory; ISettingsService encrypts them when they are persisted.
    public ConnectionViewModel(
        IFtpService ftpService,
        ISettingsService settingsService,
        ICertificateTrustStore certificateTrustStore,
        TimeProvider timeProvider,
        IStatusService status,
        ILocalizer localizer)
    {
        _ftpService = ftpService;
        _settingsService = settingsService;
        _certificateTrustStore = certificateTrustStore;
        _timeProvider = timeProvider;
        _status = status;
        _localizer = localizer;

        // Connect, Disconnect and switching to a recent connection all drive the one FTP session:
        // none of them may start while another one runs.
#pragma warning disable CA2000 // Completed instead of disposed (see below); a subject holds no unmanaged resources.
        var switching = new BehaviorSubject<bool>(false);
#pragma warning restore CA2000
        // Completed, not disposed, with this view model: a command still finishing on another thread can push
        // IsExecuting into it afterwards, and OnNext on a disposed subject throws (it crashed the process).
        // OnNext after OnCompleted is simply ignored.
        _subscriptions.Add(Disposable.Create(switching.OnCompleted));

        ConnectCommand = ReactiveCommand.CreateFromTask(
            ConnectAsync,
            this.WhenAnyValue(x => x.IsConnected).CombineLatest(switching, (connected, busy) => !connected && !busy));

        DisconnectCommand = ReactiveCommand.CreateFromTask(
            DisconnectAsync,
            this.WhenAnyValue(x => x.IsConnected).CombineLatest(switching, (connected, busy) => connected && !busy));

        SwitchConnectionCommand = ReactiveCommand.CreateFromTask<FtpConnectionEntity>(
            SwitchConnectionAsync,
            ConnectCommand.IsExecuting.CombineLatest(DisconnectCommand.IsExecuting, (c, d) => !c && !d));
        _subscriptions.Add(SwitchConnectionCommand.IsExecuting.Subscribe(switching));

        // Picking an entry in the recent-connections list switches through the command, not fire-and-forget.
        _subscriptions.Add(this.WhenAnyValue(x => x.SelectedRecentConnection)
            .WhereNotNull()
            .InvokeCommand(SwitchConnectionCommand));

        CleanCommand = ReactiveCommand.Create(CleanFields);
        SaveConnectionCommand = ReactiveCommand.CreateFromTask(SaveActiveConnectionAsync);
        DeleteConnectionCommand = ReactiveCommand.CreateFromTask<FtpConnectionEntity>(DeleteConnectionAsync);
        ShowRecentConnectionsCommand = ReactiveCommand.Create(() => { });

        _subscriptions.ReportErrorsTo(
            _localizer,
            message => _status.Report(message),
            (ConnectCommand, nameof(ConnectCommand)),
            (DisconnectCommand, nameof(DisconnectCommand)),
            (SwitchConnectionCommand, nameof(SwitchConnectionCommand)),
            (CleanCommand, nameof(CleanCommand)),
            (SaveConnectionCommand, nameof(SaveConnectionCommand)),
            (DeleteConnectionCommand, nameof(DeleteConnectionCommand)),
            (ShowRecentConnectionsCommand, nameof(ShowRecentConnectionsCommand)));

        _ = LoadRecentConnectionsAsync();
    }

    public string FtpAddress
    {
        get => _ftpAddress;
        set => this.RaiseAndSetIfChanged(ref _ftpAddress, value);
    }

    public string Username
    {
        get => _username;
        set => this.RaiseAndSetIfChanged(ref _username, value);
    }

    public string Password
    {
        get => _password;
        set => this.RaiseAndSetIfChanged(ref _password, value);
    }

    public string Port
    {
        get => _port;
        set => this.RaiseAndSetIfChanged(ref _port, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        set => this.RaiseAndSetIfChanged(ref _isConnected, value);
    }

    public int Timeout
    {
        get => _timeout;
        set => this.RaiseAndSetIfChanged(ref _timeout, value);
    }

    public int ReadWriteTimeout
    {
        get => _readWriteTimeout;
        set => this.RaiseAndSetIfChanged(ref _readWriteTimeout, value);
    }

    public bool EnableSsl
    {
        get => _enableSsl;
        set => this.RaiseAndSetIfChanged(ref _enableSsl, value);
    }

    public bool UsePassive
    {
        get => _usePassive;
        set => this.RaiseAndSetIfChanged(ref _usePassive, value);
    }

    public int BufferSize
    {
        get => _bufferSize;
        set => this.RaiseAndSetIfChanged(ref _bufferSize, value);
    }

    public int MaxRetries
    {
        get => _maxRetries;
        set => this.RaiseAndSetIfChanged(ref _maxRetries, value);
    }

    public int RetryDelay
    {
        get => _retryDelay;
        set => this.RaiseAndSetIfChanged(ref _retryDelay, value);
    }

    public bool AllowInvalidCertificates
    {
        get => _allowInvalidCertificates;
        set => this.RaiseAndSetIfChanged(ref _allowInvalidCertificates, value);
    }

    public FtpConnectionEntity? SelectedRecentConnection
    {
        get => _selectedRecentConnection;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedRecentConnection, value);
        }
    }

    public ObservableCollection<FtpConnectionEntity> RecentConnections => _recentConnections;

    public ReactiveCommand<Unit, bool> ConnectCommand { get; }
    public ReactiveCommand<Unit, Unit> DisconnectCommand { get; }
    public ReactiveCommand<FtpConnectionEntity, Unit> SwitchConnectionCommand { get; }
    public ReactiveCommand<Unit, Unit> CleanCommand { get; }
    public ReactiveCommand<Unit, Unit> SaveConnectionCommand { get; }
    public ReactiveCommand<FtpConnectionEntity, Unit> DeleteConnectionCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowRecentConnectionsCommand { get; }

    /// <summary>
    /// Asks the user whether to trust a server certificate that failed validation. The view registers the
    /// handler (a dialog); without a handler the certificate is not trusted.
    /// </summary>
    public Interaction<CertificateInfo, bool> ConfirmUntrustedCertificate { get; } = new();

    /// <summary>
    /// The settings the current session was opened with, or null when not connected. File operations use this
    /// snapshot, so editing the address or port fields while connected does not redirect them.
    /// </summary>
    public FtpConfiguration? ActiveConfiguration => _activeConnection?.Configuration;

    public event EventHandler? ConnectionEstablished;
    public event EventHandler? ConnectionLost;

    public FtpConfiguration CreateConfiguration()
    {
        var validation = FtpConnectionValidator.Validate(FtpAddress, Username, Password, Port);
        if (!validation.IsValid || !ParsedFtpAddress.TryParse(FtpAddress, out var address))
        {
            throw new InvalidOperationException(validation.ErrorMessage);
        }

        var portNumber = int.Parse(Port, NumberStyles.None, CultureInfo.InvariantCulture);
        var anonymous = FtpConnectionValidator.IsAnonymous(Username);

        return new FtpConfiguration
        {
            FtpAddress = address.Host,
            Username = anonymous ? AppConstants.AnonymousFtpUser : Username,
            // Anonymous FTP sends an e-mail address as the password when the user left it empty.
            Password = anonymous && string.IsNullOrEmpty(Password) ? AppConstants.AnonymousFtpEmail : Password,
            Port = address.ResolvePort(portNumber),
            Timeout = Timeout,
            ReadWriteTimeout = ReadWriteTimeout,
            // ftps:// and ftpes:// ask for TLS whatever the SSL option says.
            EnableSsl = EnableSsl || address.TlsMode != FtpTlsMode.FromSettings,
            UseImplicitTls = address.TlsMode == FtpTlsMode.Implicit,
            UsePassive = UsePassive,
            BufferSize = BufferSize,
            MaxRetries = MaxRetries,
            RetryDelay = RetryDelay,
            AllowInvalidCertificates = AllowInvalidCertificates
        };
    }

    private async Task<bool> ConnectAsync(CancellationToken cancellationToken = default)
    {
        StaticFileLogger.LogInformation($"Attempting to connect to {FtpAddress}");
        try
        {
            _status.Report(_localizer.GetString("StatusConnecting"));

            // Snapshot the fields: the user may edit them while the connection is being opened.
            var typedAddress = FtpAddress.Trim();
            var configuration = CreateConfiguration();
            bool isConnected;
            try
            {
                isConnected = await _ftpService.ConnectAsync(configuration, cancellationToken).ConfigureAwait(true);
            }
            catch (UntrustedCertificateException ex) when (ex.Certificate is not null)
            {
                if (!await AskToTrustCertificateAsync(ex.Certificate).ConfigureAwait(true))
                {
                    IsConnected = false;
                    _status.Report(
                        _localizer.GetString("CertificateNotTrusted"));
                    return false;
                }

                await _certificateTrustStore.TrustAsync(ex.Certificate, cancellationToken).ConfigureAwait(true);
                isConnected = await _ftpService.ConnectAsync(configuration, cancellationToken).ConfigureAwait(true);
            }

            if (isConnected)
            {
                _activeConnection = new ActiveConnection(typedAddress, configuration);
                IsConnected = true;
                _status.Report(_localizer.GetString("StatusConnected"));
                StaticFileLogger.LogInformation($"Successfully connected to {configuration.FtpAddress}");
                await SaveConnectionAsync(_activeConnection, cancellationToken).ConfigureAwait(true);
                ConnectionEstablished?.Invoke(this, EventArgs.Empty);
                return true;
            }

            _activeConnection = null;
            IsConnected = false;
            _status.Report(_localizer.GetString("StatusConnectFailed"));
            StaticFileLogger.LogError($"Failed to connect to {FtpAddress}");
            return false;
        }
        catch (Exception ex)
        {
            _activeConnection = null;
            IsConnected = false;
            _status.Report(_localizer.Format("StatusConnectionError", ex.Message));
            StaticFileLogger.LogError($"Connection error: {ex.Message}");
            return false;
        }
    }

    private async Task<bool> AskToTrustCertificateAsync(CertificateInfo certificate)
    {
        try
        {
            return await ConfirmUntrustedCertificate.Handle(certificate);
        }
        catch (UnhandledInteractionException<CertificateInfo, bool>)
        {
            // No view is listening (e.g. in tests): never trust silently.
            return false;
        }
    }

    private async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        StaticFileLogger.LogInformation("Disconnecting from FTP server");
        try
        {
            await _ftpService.DisconnectAsync(cancellationToken).ConfigureAwait(true);
            _activeConnection = null;
            IsConnected = false;
            _status.Report(_localizer.GetString("StatusDisconnected"));
            StaticFileLogger.LogInformation("Successfully disconnected from FTP server");
            ConnectionLost?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _status.Report(_localizer.Format("StatusDisconnectError", ex.Message));
            StaticFileLogger.LogError($"Disconnect failed: {ex.Message}");
        }
    }

    private void CleanFields()
    {
        FtpAddress = string.Empty;
        Username = string.Empty;
        Password = string.Empty;
        Port = AppConstants.DefaultFtpPort.ToString(CultureInfo.InvariantCulture);
        _status.Report(_localizer.GetString("StatusFieldsCleared"));
    }

    private Task SaveActiveConnectionAsync(CancellationToken cancellationToken) =>
        _activeConnection is null ? Task.CompletedTask : SaveConnectionAsync(_activeConnection, cancellationToken);

    private async Task SaveConnectionAsync(ActiveConnection active, CancellationToken cancellationToken)
    {
        try
        {
            var configuration = active.Configuration;
            var connection = new FtpConnectionEntity
            {
                Name = active.TypedAddress,
                Address = active.TypedAddress,
                Username = configuration.Username,
                Password = configuration.Password,
                LastUsed = _timeProvider.GetUtcNow().UtcDateTime,
                Port = configuration.Port,
                EnableSsl = configuration.EnableSsl,
                UsePassive = configuration.UsePassive,
                AllowInvalidCertificates = configuration.AllowInvalidCertificates
            };

            var connections = _recentConnections.ToList();
            var existing = connections.FirstOrDefault(c =>
                c.Address.Equals(connection.Address, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                connections.Remove(existing);
            }

            connections.Add(connection);
            var toSave = connections.OrderByDescending(c => c.LastUsed).Take(10).ToList();

            await _settingsService.SaveConnectionsAsync(toSave, cancellationToken).ConfigureAwait(true);
            await LoadRecentConnectionsAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StaticFileLogger.LogError($"Error saving connection: {ex.Message}");
        }
    }

    private async Task SwitchConnectionAsync(FtpConnectionEntity connection,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (IsConnected)
            {
                await DisconnectAsync(cancellationToken).ConfigureAwait(true);
            }

            FtpAddress = connection.Address;
            Username = connection.Username;
            Password = connection.Password;
            Port = connection.Port.ToString(CultureInfo.InvariantCulture);
            EnableSsl = connection.EnableSsl;
            UsePassive = connection.UsePassive;
            AllowInvalidCertificates = connection.AllowInvalidCertificates;

            if (string.IsNullOrEmpty(connection.Password) && !FtpConnectionValidator.IsAnonymous(connection.Username))
            {
                // The saved password could not be decrypted (another Windows user or computer): ask for it.
                _status.Report(_localizer.GetString("SavedPasswordUnavailable"));
                return;
            }

            await ConnectAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _status.Report(_localizer.Format("StatusSwitchConnectionError", ex.Message));
        }
        finally
        {
            SelectedRecentConnection = null;
        }
    }

    private async Task LoadRecentConnectionsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var connections = await _settingsService.LoadConnectionsAsync(cancellationToken).ConfigureAwait(true) ??
                              new List<FtpConnectionEntity>();
            _recentConnections.Clear();
            foreach (var connection in connections.OrderByDescending(c => c.LastUsed))
            {
                _recentConnections.Add(connection);
            }
        }
        catch (Exception ex)
        {
            _status.Report(_localizer.Format("StatusLoadConnectionsError", ex.Message));
            _recentConnections.Clear();
        }
    }

    private async Task DeleteConnectionAsync(FtpConnectionEntity connection,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _settingsService.DeleteConnectionAsync(connection, cancellationToken).ConfigureAwait(true);
            _recentConnections.Remove(connection);
            _status.Report(_localizer.GetString("StatusConnectionRemoved"));
        }
        catch (Exception ex)
        {
            _status.Report(_localizer.Format("StatusRemoveConnectionError", ex.Message));
        }
    }

    public void Dispose()
    {
        _subscriptions.Dispose();
        ConnectCommand.Dispose();
        DisconnectCommand.Dispose();
        SwitchConnectionCommand.Dispose();
        CleanCommand.Dispose();
        SaveConnectionCommand.Dispose();
        DeleteConnectionCommand.Dispose();
        ShowRecentConnectionsCommand.Dispose();
    }
}
