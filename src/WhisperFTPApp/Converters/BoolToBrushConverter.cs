using System.Globalization;
using Avalonia.Data.Converters;

namespace WhisperFTPApp.Converters;

/// <summary>true → green, false → red, anything else (null: not checked) → grey.</summary>
internal sealed class BoolToBrushConverter : IValueConverter
{
    public static readonly BoolToBrushConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        true => StatusBrushes.Success,
        false => StatusBrushes.Failure,
        _ => StatusBrushes.Unknown,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
