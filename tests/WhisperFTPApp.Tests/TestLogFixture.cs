using WhisperFTPApp.Logger;
using WhisperFTPApp.Tests;

[assembly: AssemblyFixture(typeof(TestLogFixture))]

namespace WhisperFTPApp.Tests;

/// <summary>
/// Created once before any test runs: points the app's static logger at a temporary folder, so test runs
/// (connection errors, cancelled transfers...) no longer land in the user's real log.
/// </summary>
public sealed class TestLogFixture : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly LogFileWriter _writer;

    public TestLogFixture()
    {
        _writer = new LogFileWriter(_directory.Path, TimeProvider.System);
        StaticFileLogger.Configure(_writer);
    }

    public void Dispose()
    {
        _writer.Dispose();
        _directory.Dispose();
    }
}
