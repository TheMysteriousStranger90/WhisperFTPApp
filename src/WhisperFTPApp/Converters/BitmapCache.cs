using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace WhisperFTPApp.Converters;

/// <summary>
/// Decoded images shared by the converters. A binding converter runs again on every template recycle and
/// property change; decoding a new <see cref="Bitmap"/> each time (and never disposing it) leaked memory.
/// The app has a handful of fixed backgrounds, so the cache stays small and lives for the whole session.
/// </summary>
internal static class BitmapCache
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, Bitmap> FullSize = new(StringComparer.Ordinal);
    private static readonly Dictionary<(string Path, int Width), Bitmap> Thumbnails = [];

    /// <summary>The image at <paramref name="path"/> (an avares:// URI or a file path) at full resolution.</summary>
    public static Bitmap GetFullSize(string path)
    {
        lock (Gate)
        {
            if (!FullSize.TryGetValue(path, out var bitmap))
            {
                using var stream = Open(path);
                bitmap = new Bitmap(stream);
                FullSize[path] = bitmap;
            }

            return bitmap;
        }
    }

    /// <summary>The image decoded straight to <paramref name="width"/> pixels wide, for previews.</summary>
    public static Bitmap GetThumbnail(string path, int width)
    {
        lock (Gate)
        {
            if (!Thumbnails.TryGetValue((path, width), out var bitmap))
            {
                using var stream = Open(path);
                bitmap = Bitmap.DecodeToWidth(stream, width, BitmapInterpolationMode.HighQuality);
                Thumbnails[(path, width)] = bitmap;
            }

            return bitmap;
        }
    }

    private static Stream Open(string path) =>
        path.StartsWith("avares://", StringComparison.Ordinal)
            ? AssetLoader.Open(new Uri(path))
            : File.OpenRead(path);
}
