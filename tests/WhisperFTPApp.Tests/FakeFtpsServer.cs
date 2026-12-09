using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace WhisperFTPApp.Tests;

/// <summary>
/// A minimal explicit-FTPS server on the loopback interface: just enough of the protocol for FluentFTP to
/// connect (greeting, AUTH TLS, USER/PASS, FEAT, QUIT). It stands in for the real FTP boundary in tests.
/// </summary>
internal sealed class FakeFtpsServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2 _certificate;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _acceptLoop;

    public FakeFtpsServer(X509Certificate2 certificate)
    {
        _certificate = certificate;
        _listener.Start();
        _acceptLoop = AcceptLoopAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        try
        {
            await _acceptLoop;
        }
        catch (OperationCanceledException)
        {
            // stopping
        }

        _stop.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            Stream stream = client.GetStream();
            SslStream? tls = null;
            try
            {
                var (reader, writer) = CreateReaderWriter(stream);
                await writer.WriteLineAsync("220 Fake FTPS server ready");

                while (await reader.ReadLineAsync(_stop.Token) is { } line)
                {
                    var command = line.Split(' ', 2)[0].ToUpperInvariant();
                    switch (command)
                    {
                        case "AUTH":
                            await writer.WriteLineAsync("234 AUTH TLS successful");
                            tls = new SslStream(stream, leaveInnerStreamOpen: true);
                            // The client may reject our certificate here; that ends the connection.
                            await tls.AuthenticateAsServerAsync(_certificate, clientCertificateRequired: false,
                                checkCertificateRevocation: false);
                            (reader, writer) = CreateReaderWriter(tls);
                            break;
                        case "USER":
                            await writer.WriteLineAsync("331 Password required");
                            break;
                        case "PASS":
                            await writer.WriteLineAsync("230 Logged in");
                            break;
                        case "FEAT":
                            await writer.WriteLineAsync("211 End");
                            break;
                        case "PWD":
                            await writer.WriteLineAsync("257 \"/\" is the current directory");
                            break;
                        case "QUIT":
                            await writer.WriteLineAsync("221 Goodbye");
                            return;
                        default:
                            await writer.WriteLineAsync("200 OK");
                            break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException
                                           or System.Security.Authentication.AuthenticationException)
            {
                // The client closed the connection or rejected the certificate.
            }
            finally
            {
                if (tls is not null)
                {
                    await tls.DisposeAsync();
                }
            }
        }
    }

    private static (StreamReader Reader, StreamWriter Writer) CreateReaderWriter(Stream stream)
    {
        var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false,
            bufferSize: 1024, leaveOpen: true);
        var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 1024, leaveOpen: true)
        { NewLine = "\r\n", AutoFlush = true };
        return (reader, writer);
    }
}
