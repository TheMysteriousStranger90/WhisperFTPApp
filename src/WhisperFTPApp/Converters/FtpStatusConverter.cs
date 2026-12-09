using System.Globalization;
using Avalonia.Data.Converters;

namespace WhisperFTPApp.Converters;

/// <summary>A network's "has an open FTP server" flag as a dot colour: blue, red, or grey when unknown.</summary>
internal sealed class FtpStatusConverter : IValueConverter
{
    public static FtpStatusConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        true => StatusBrushes.Busy,
        false => StatusBrushes.Failure,
        _ => StatusBrushes.Unknown,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
