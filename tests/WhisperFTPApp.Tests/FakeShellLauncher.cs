using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Tests;

/// <summary>Records what would be opened instead of starting Settings or Explorer.</summary>
internal sealed class FakeShellLauncher : IShellLauncher
{
    public List<string> Opened { get; } = [];

    public void Open(string target) => Opened.Add(target);
}
