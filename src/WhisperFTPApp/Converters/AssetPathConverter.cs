using System.Globalization;
using Avalonia.Data.Converters;
using WhisperFTPApp.Logger;

namespace WhisperFTPApp.Converters;

/// <summary>Background preview in the settings page: a cached thumbnail instead of the full-size photo.</summary>
internal sealed class AssetPathConverter : IValueConverter
{
    // Previews are shown 200 px wide; twice that keeps them sharp on high-DPI screens.
    private const int ThumbnailWidth = 400;

    public static readonly AssetPathConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path)
        {
            return null;
        }

        try
        {
            return BitmapCache.GetThumbnail(path, ThumbnailWidth);
        }
        catch (Exception ex) when (ex is IOException or UriFormatException or ArgumentException
                                       or UnauthorizedAccessException)
        {
            StaticFileLogger.LogError($"Error loading background preview {path}: {ex.Message}");
            return null;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
