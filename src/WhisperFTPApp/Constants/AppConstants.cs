namespace WhisperFTPApp.Constants;

internal static class AppConstants
{
    public const string DefaultBackground = "avares://AzioWhisperFTP/Assets/Image (3).jpg";
    public const string AvaresPrefix = "avares://AzioWhisperFTP";
    public const string DefaultLanguage = "en";

    // RFC 1635: anonymous FTP sends "anonymous" as the user and an e-mail address in place of a password.
    // This is a public convention, not a secret.
    public const string AnonymousFtpUser = "anonymous";
    public const string AnonymousFtpEmail = "anonymous@example.com";

    public const int DefaultFtpPort = 21;
    public const int DefaultImplicitFtpsPort = 990;
    public const int DefaultTimeout = 30000;
    public const int DefaultReadWriteTimeout = 60000;
    public const int DefaultBufferSize = 2097152;
    public const int DefaultMaxRetries = 3;
    public const int DefaultRetryDelay = 3000;
    public const int FtpScanConcurrency = 10;
    public const int ConnectionRetryBaseDelay = 2000;
}
