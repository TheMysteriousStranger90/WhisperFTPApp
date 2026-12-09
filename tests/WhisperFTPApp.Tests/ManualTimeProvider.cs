namespace WhisperFTPApp.Tests;

/// <summary>A clock the test moves by hand, in UTC so local dates do not depend on the machine's time zone.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => Now;
}
