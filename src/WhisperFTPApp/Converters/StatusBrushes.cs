using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace WhisperFTPApp.Converters;

/// <summary>
/// The status colours of the scan results. Immutable and shared: the converters used to allocate a new brush for
/// every cell on every update.
/// </summary>
internal static class StatusBrushes
{
    public static readonly IImmutableSolidColorBrush Success = new ImmutableSolidColorBrush(Color.FromRgb(76, 175, 80));
    public static readonly IImmutableSolidColorBrush Failure = new ImmutableSolidColorBrush(Color.FromRgb(244, 67, 54));
    public static readonly IImmutableSolidColorBrush Unknown = new ImmutableSolidColorBrush(Color.FromRgb(158, 158, 158));
    public static readonly IImmutableSolidColorBrush Busy = new ImmutableSolidColorBrush(Color.FromRgb(33, 150, 243));
    public static readonly IImmutableSolidColorBrush Warning = new ImmutableSolidColorBrush(Color.FromRgb(255, 152, 0));
    public static readonly IImmutableSolidColorBrush NeedsAction = new ImmutableSolidColorBrush(Color.FromRgb(156, 39, 176));
}
