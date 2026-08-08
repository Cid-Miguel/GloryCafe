using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.IntegrationTests.Fakes;

/// <summary>
/// Deterministic clock so persisted timestamps and the business order date
/// never depend on when the suite happens to run.
///
/// The two defaults are consistent with each other: 2026-08-05 23:00 UTC is
/// 2026-08-06 09:00 in Australia/Brisbane, the business time zone.
/// </summary>
public sealed class FakeClock : IClock
{
    private static readonly TimeZoneInfo BusinessTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Australia/Brisbane");

    public DateTime UtcNow { get; set; } = new(2026, 8, 5, 23, 0, 0, DateTimeKind.Utc);

    public DateOnly TodayInBusinessTimeZone { get; set; } = new(2026, 8, 6);

    /// <summary>
    /// Performs the real conversion rather than returning the input: a
    /// fake that skipped it would make a timezone bug invisible to every
    /// test that uses this clock.
    /// </summary>
    public DateTime ToBusinessTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(Normalise(utc), BusinessTimeZone);

    // Must match SystemClock exactly, including treating Unspecified as
    // UTC rather than as machine-local — see the note there.
    private static DateTime Normalise(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
