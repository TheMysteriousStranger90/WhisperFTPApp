using System.Diagnostics;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Services;

internal sealed class ShellLauncher : IShellLauncher
{
    // Process.Start can throw (Win32Exception when nothing handles the URI); callers run it in a command,
    // whose ThrownExceptions are reported.
    public void Open(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true })?.Dispose();
    }
}
