using System.Globalization;
using Avalonia.Data.Converters;
using WhisperFTPApp.Converters;
using WhisperFTPApp.Enums;

namespace WhisperFTPApp.Tests.Converters;

public sealed class StatusBrushConvertersTests
{
    private static object Convert(IValueConverter converter, object? value) =>
        converter.Convert(value, typeof(object), null, CultureInfo.InvariantCulture)!;

    [Fact]
    public void BoolToBrushConverter_MapsTrueFalseAndNotCheckedToThreeColours()
    {
        // Act & Assert: null is "anonymous login not checked" since the scanner only tries it on request
        Assert.Same(StatusBrushes.Success, Convert(BoolToBrushConverter.Instance, true));
        Assert.Same(StatusBrushes.Failure, Convert(BoolToBrushConverter.Instance, false));
        Assert.Same(StatusBrushes.Unknown, Convert(BoolToBrushConverter.Instance, null));
    }

    [Fact]
    public void BoolToBrushConverter_ReturnsTheSameBrushEveryTime()
    {
        // Act: the old converter allocated a new brush for every cell on every refresh
        var first = Convert(BoolToBrushConverter.Instance, true);
        var second = Convert(BoolToBrushConverter.Instance, true);

        // Assert
        Assert.Same(first, second);
    }

    [Fact]
    public void FtpStatusConverter_MapsTheFtpFlag()
    {
        // Act & Assert
        Assert.Same(StatusBrushes.Busy, Convert(FtpStatusConverter.Instance, true));
        Assert.Same(StatusBrushes.Failure, Convert(FtpStatusConverter.Instance, false));
        Assert.Same(StatusBrushes.Unknown, Convert(FtpStatusConverter.Instance, "not a bool"));
    }

    [Theory]
    [InlineData(FtpScanStatus.Found)]
    [InlineData(FtpScanStatus.NotFound)]
    [InlineData(FtpScanStatus.Scanning)]
    [InlineData(FtpScanStatus.Error)]
    [InlineData(FtpScanStatus.RequiresConnection)]
    [InlineData(FtpScanStatus.NotScanned)]
    public void ScanStatusColorConverter_GivesEveryStatusASharedBrush(FtpScanStatus status)
    {
        // Act
        var brush = ScanStatusColorConverter.Instance.Convert([status], typeof(object), null,
            CultureInfo.InvariantCulture);

        // Assert
        Assert.Same(brush, ScanStatusColorConverter.Instance.Convert([status], typeof(object), null,
            CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ScanStatusColorConverter_WithoutAStatus_IsGrey()
    {
        // Act
        var brush = ScanStatusColorConverter.Instance.Convert([], typeof(object), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.Same(StatusBrushes.Unknown, brush);
    }

    public static TheoryData<string> OneWayConverters =>
    [
        nameof(BoolToBrushConverter), nameof(FtpStatusConverter), nameof(FileSizeConverter),
        nameof(TimeSpanToMillisecondsConverter), nameof(AssetPathConverter), nameof(WindowBackgroundConverter),
    ];

    [Theory]
    [MemberData(nameof(OneWayConverters))]
    public void ConvertBack_OnAOneWayConverter_ThrowsNotSupported(string name)
    {
        // Arrange
        IValueConverter converter = name switch
        {
            nameof(BoolToBrushConverter) => BoolToBrushConverter.Instance,
            nameof(FtpStatusConverter) => FtpStatusConverter.Instance,
            nameof(FileSizeConverter) => FileSizeConverter.Instance,
            nameof(TimeSpanToMillisecondsConverter) => TimeSpanToMillisecondsConverter.Instance,
            nameof(AssetPathConverter) => AssetPathConverter.Instance,
            _ => WindowBackgroundConverter.Instance,
        };

        // Act & Assert: NotImplementedException said "not written yet"; these are one-way by design
        Assert.Throws<NotSupportedException>(
            () => converter.ConvertBack(null, typeof(object), null, CultureInfo.InvariantCulture));
    }
}
