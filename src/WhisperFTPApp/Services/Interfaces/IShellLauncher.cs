namespace WhisperFTPApp.Services.Interfaces;

/// <summary>Opens a URI or folder with the Windows shell (Settings pages, Explorer) on behalf of a view model.</summary>
public interface IShellLauncher
{
    void Open(string target);
}
