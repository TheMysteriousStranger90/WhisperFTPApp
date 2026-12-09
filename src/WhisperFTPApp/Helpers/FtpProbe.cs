using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Helpers;

/// <summary>
/// Checks whether a host runs an FTP server by talking to its control port directly (replaces the obsolete
/// FtpWebRequest, SYSLIB0014). It reads the 220 greeting, asks AUTH TLS to learn about FTPS, and logs in
/// anonymously only when asked to: logging in to other people's servers is not something to do silently.
/// </summary>
internal static class FtpProbe
{
    private static readonly Encoding ControlEncoding = Encoding.Latin1;

    /// <returns>null when nothing listens or the listener does not greet like an FTP server.</returns>
    public static async Task<FtpProbeResult?> ProbeAsync(IPAddress host, int port, bool tryAnonymousLogin,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);

        string banner;
        bool supportsTls;
        using (var session = await ConnectAsync(host, port, timeout, cancellationToken).ConfigureAwait(false))
        {
            if (session is null)
            {
                return null;
            }

            var greeting = await session.ReadReplyAsync(cancellationToken).ConfigureAwait(false);
            if (greeting is not { Code: 220 })
            {
                return null;
            }

            banner = greeting.Value.Text;

            // 234: go ahead with the TLS handshake. The probe does not do it; closing the socket is enough.
            var auth = await session.SendAsync("AUTH TLS", cancellationToken).ConfigureAwait(false);
            supportsTls = auth is { Code: 234 };
        }

        bool? anonymous = tryAnonymousLogin
            ? await TryAnonymousLoginAsync(host, port, timeout, cancellationToken).ConfigureAwait(false)
            : null;

        return new FtpProbeResult(banner, supportsTls, anonymous);
    }

    /// <summary>The server product named in a greeting, for the results list.</summary>
    public static string GetServerType(string? banner) => banner switch
    {
        null or "" => "Unknown",
        _ when banner.Contains("FILEZILLA", StringComparison.OrdinalIgnoreCase) => "FileZilla Server",
        _ when banner.Contains("PROFTPD", StringComparison.OrdinalIgnoreCase) => "ProFTPD",
        _ when banner.Contains("VSFTPD", StringComparison.OrdinalIgnoreCase) => "vsftpd",
        _ when banner.Contains("PURE-FTPD", StringComparison.OrdinalIgnoreCase) => "Pure-FTPd",
        _ when banner.Contains("MICROSOFT", StringComparison.OrdinalIgnoreCase) => "Microsoft IIS FTP",
        _ when banner.Contains("SERV-U", StringComparison.OrdinalIgnoreCase) => "Serv-U FTP",
        _ when banner.Contains("WU-FTPD", StringComparison.OrdinalIgnoreCase) => "WU-FTPD",
        _ => "Generic FTP Server",
    };

    [SuppressMessage("Security", "S2068:Credentials should not be hard-coded",
        Justification = "RFC 1635 anonymous FTP login: the e-mail placeholder is a public convention, not a secret.")]
    private static async Task<bool> TryAnonymousLoginAsync(IPAddress host, int port, TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var session = await ConnectAsync(host, port, timeout, cancellationToken).ConfigureAwait(false);
        if (session is null
            || await session.ReadReplyAsync(cancellationToken).ConfigureAwait(false) is not { Code: 220 })
        {
            return false;
        }

        var user = await session.SendAsync($"USER {AppConstants.AnonymousFtpUser}", cancellationToken)
            .ConfigureAwait(false);
        var loggedIn = user switch
        {
            { Code: 230 } => true,
            { Code: 331 } => await session.SendAsync($"PASS {AppConstants.AnonymousFtpEmail}", cancellationToken)
                .ConfigureAwait(false) is { Code: 230 },
            _ => false,
        };

        await session.SendAsync("QUIT", cancellationToken).ConfigureAwait(false);
        return loggedIn;
    }

    private static async Task<ControlSession?> ConnectAsync(IPAddress host, int port, TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        TcpClient? client = new(host.AddressFamily);
        try
        {
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectTimeout.CancelAfter(timeout);
            await client.ConnectAsync(host, port, connectTimeout.Token).ConfigureAwait(false);

            var session = new ControlSession(client, timeout);
            client = null; // the session owns it now
            return session;
        }
        catch (Exception ex) when (ex is SocketException or IOException
                                       || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
        finally
        {
            client?.Dispose();
        }
    }

    /// <summary>One FTP control connection: send a command, read the (possibly multi-line) reply.</summary>
    private sealed class ControlSession(TcpClient client, TimeSpan timeout) : IDisposable
    {
        private readonly NetworkStream _stream = client.GetStream();
        private readonly StreamReader _reader = new(client.GetStream(), ControlEncoding, false, 1024, leaveOpen: true);

        /// <returns>null when the server sends nothing in time or closes the connection.</returns>
        public async Task<(int Code, string Text)?> SendAsync(string command, CancellationToken cancellationToken)
        {
            try
            {
                var bytes = ControlEncoding.GetBytes(command + "\r\n");
                await _stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                return null;
            }

            return await ReadReplyAsync(cancellationToken).ConfigureAwait(false);
        }

        // "220 Ready" or "220-Welcome" ... "220 Ready": a multi-line reply ends with the code and a space.
        public async Task<(int Code, string Text)?> ReadReplyAsync(CancellationToken cancellationToken)
        {
            using var replyTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            replyTimeout.CancelAfter(timeout);
            try
            {
                var first = await _reader.ReadLineAsync(replyTimeout.Token).ConfigureAwait(false);
                if (first is null || first.Length < 3 || !int.TryParse(first.AsSpan(0, 3), out var code))
                {
                    return null;
                }

                var text = new StringBuilder(first.Length > 4 ? first[4..] : string.Empty);
                if (first.Length > 3 && first[3] == '-')
                {
                    var end = $"{code} ";
                    var continuation = $"{code}-";
                    while (await _reader.ReadLineAsync(replyTimeout.Token).ConfigureAwait(false) is { } line)
                    {
                        var last = line.StartsWith(end, StringComparison.Ordinal);
                        var numbered = last || line.StartsWith(continuation, StringComparison.Ordinal);
                        text.Append(' ').Append(numbered ? line[4..] : line);
                        if (last)
                        {
                            break;
                        }
                    }
                }

                return (code, text.ToString().Trim());
            }
            catch (Exception ex) when (ex is IOException
                                           || (ex is OperationCanceledException
                                               && !cancellationToken.IsCancellationRequested))
            {
                return null;
            }
        }

        public void Dispose()
        {
            _reader.Dispose();
            _stream.Dispose();
            client.Dispose();
        }
    }
}
