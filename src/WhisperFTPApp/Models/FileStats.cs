namespace WhisperFTPApp.Models;

/// <summary>The figures under a file list: how many files it shows and how large they are.</summary>
public sealed record FileStats(int TotalItems, long TotalSize, int SelectedItems, long SelectedSize)
{
    public static FileStats Empty { get; } = new(0, 0, 0, 0);

    /// <summary>Counts files only: folders (and the ".." entry) have no size of their own.</summary>
    public static FileStats From(IEnumerable<FileSystemItem> items, FileSystemItem? selected)
    {
        ArgumentNullException.ThrowIfNull(items);

        var files = items.Where(item => !item.IsDirectory).ToList();
        return new FileStats(files.Count, files.Sum(file => file.Size),
            selected is null ? 0 : 1, selected is { IsDirectory: false } ? selected.Size : 0);
    }
}
