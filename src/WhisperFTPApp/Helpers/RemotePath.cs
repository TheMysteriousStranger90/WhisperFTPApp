namespace WhisperFTPApp.Helpers;

/// <summary>FTP paths always use '/', unlike <see cref="Path"/> on Windows.</summary>
internal static class RemotePath
{
    public static string Combine(string directory, string name)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(name);

        if (directory.Length == 0)
        {
            return "/" + name;
        }

        return directory.EndsWith('/') ? directory + name : $"{directory}/{name}";
    }
}
