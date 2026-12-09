namespace WhisperFTPApp.Models.Transfer;

/// <summary>Everything a transfer will do, worked out before the first byte moves.</summary>
/// <param name="Directories">Folders to create, parents before children.</param>
/// <param name="Files">Files to transfer, in order.</param>
/// <param name="Failures">Items that could not even be planned (e.g. a folder that cannot be listed).</param>
internal sealed record TransferPlan(
    IReadOnlyList<string> Directories,
    IReadOnlyList<TransferEntry> Files,
    IReadOnlyList<TransferFailure> Failures)
{
    public long TotalBytes => Files.Sum(f => f.Size);
}
