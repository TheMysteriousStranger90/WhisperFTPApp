using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace WhisperFTPApp.Tests;

/// <summary>
/// A loopback TCP server that speaks just enough FTP for scanner probes: it sends a greeting, answers commands
/// from a table and records every command it receives.
/// </summary>
internal sealed class FakeFtpControlServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _acceptLoop;
    private readonly string? _greeting;
    private readonly Dictionary<string, string> _replies;

    /// <param name="greeting">Sent on connect, e.g. "220 Ready"; null sends nothing (not an FTP server).</param>
    /// <param name="replies">Reply per command word (USER, PASS, AUTH, QUIT); unknown commands get "500".</param>
    public FakeFtpControlServer(string? greeting, Dictionary<string, string> replies)
    {
        _greeting = greeting;
        _replies = replies;
        _listener.Start();
        _acceptLoop = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public ConcurrentQueue<string> Commands { get; } = new();

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = ServeAsync(client);
            }
        }
        catch (OperationCanceledException)
        {
            // stopped
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.Latin1, false, 1024, leaveOpen: true);
                if (_greeting is not null)
                {
                    await WriteAsync(stream, _greeting);
                }

                while (await reader.ReadLineAsync(_stop.Token) is { } line)
                {
                    Commands.Enqueue(line);
                    var word = line.Split(' ')[0].ToUpperInvariant();
                    await WriteAsync(stream, _replies.GetValueOrDefault(word, "500 Unknown command"));
                    if (word is "QUIT" || _replies.GetValueOrDefault(word, string.Empty).StartsWith("234", StringComparison.Ordinal))
                    {
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // the probe hung up
            }
        }
    }

    private Task WriteAsync(NetworkStream stream, string reply) =>
        stream.WriteAsync(Encoding.Latin1.GetBytes(reply.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n"), _stop.Token).AsTask();

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        await _acceptLoop;
        _stop.Dispose();
    }
}
