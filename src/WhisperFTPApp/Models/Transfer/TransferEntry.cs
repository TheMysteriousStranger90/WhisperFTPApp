namespace WhisperFTPApp.Models.Transfer;

/// <summary>One file to upload or download.</summary>
/// <param name="Source">Local path (upload) or remote path (download).</param>
/// <param name="Target">Remote path (upload) or local path (download).</param>
/// <param name="Size">Size in bytes as far as known (0 if the server did not report it).</param>
/// <param name="DisplayName">Path relative to the selected item, shown in status and failure lists.</param>
/// <param name="IsSelectedItem">The user selected this file directly (not found inside a selected folder).</param>
internal sealed record TransferEntry(string Source, string Target, long Size, string DisplayName, bool IsSelectedItem);
