using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using WhisperFTPApp.Logger;

namespace WhisperFTPApp.Converters;

/// <summary>Window background: a brush over the cached image, so switching backgrounds does not leak bitmaps.</summary>
internal sealed class WindowBackgroundConverter : IValueConverter
{
    public static readonly WindowBackgroundConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            // The brush is cheap; the bitmap it draws is shared and owned by BitmapCache.
            return new ImageBrush(BitmapCache.GetFullSize(path))
            {
                Stretch = Stretch.UniformToFill
            };
        }
        catch (Exception ex) when (ex is IOException or UriFormatException or ArgumentException
                                       or UnauthorizedAccessException)
        {
            StaticFileLogger.LogError($"Error loading background image {path}: {ex.Message}");
            return null;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
