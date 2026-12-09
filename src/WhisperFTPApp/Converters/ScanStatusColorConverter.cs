using System.Globalization;
using Avalonia.Data.Converters;
using WhisperFTPApp.Enums;

namespace WhisperFTPApp.Converters;

internal sealed class ScanStatusColorConverter : IMultiValueConverter
{
    public static readonly ScanStatusColorConverter Instance = new();

    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var status = values.Count > 0 ? values[0] as FtpScanStatus? : null;
        return status switch
        {
            FtpScanStatus.Scanning => StatusBrushes.Busy,
            FtpScanStatus.Found => StatusBrushes.Success,
            FtpScanStatus.NotFound => StatusBrushes.Warning,
            FtpScanStatus.Error => StatusBrushes.Failure,
            FtpScanStatus.RequiresConnection => StatusBrushes.NeedsAction,
            _ => StatusBrushes.Unknown,
        };
    }

#pragma warning disable S2325 // Methods and properties that don't access instance data should be static
    public object?[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException("ConvertBack is not supported for ScanStatusColorConverter");
    }
#pragma warning restore S2325
}
