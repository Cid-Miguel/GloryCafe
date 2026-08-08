using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.Tests.Fakes;

/// <summary>
/// Deterministic clock for unit tests. Mirrors the one in
/// GloryCafe.IntegrationTests — duplicated rather than shared because a
/// test-support project for a single 30-line fake is more machinery than
/// it saves. Extract it if a third copy appears.
///
/// The defaults are consistent: 2026-08-05 23:00 UTC is 2026-08-06 09:00
/// in Australia/Brisbane — a Thursday morning, inside trading hours, so
/// tests that are not about opening hours are unaffected by them.
/// </summary>
public sealed class FakeClock : IClock
{
    private static readonly TimeZoneInfo BusinessTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Australia/Brisbane");

    public DateTime UtcNow { get; set; } = new(2026, 8, 5, 23, 0, 0, DateTimeKind.Utc);

    public DateOnly TodayInBusinessTimeZone =>
        DateOnly.FromDateTime(ToBusinessTime(UtcNow));

    /// <summary>
    /// Performs the real conversion rather than returning the input: a
    /// fake that skipped it would make a timezone bug invisible.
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
