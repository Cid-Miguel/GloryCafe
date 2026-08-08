using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.Infrastructure.Common;

public class SystemClock : IClock
{
    private static readonly TimeZoneInfo BusinessTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Australia/Brisbane");

    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly TodayInBusinessTimeZone =>
        DateOnly.FromDateTime(ToBusinessTime(DateTime.UtcNow));

    public DateTime ToBusinessTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(Normalise(utc), BusinessTimeZone);

    /// <summary>
    /// Values read back from PostgreSQL arrive as Utc, but a caller can
    /// hand us an Unspecified one.
    ///
    /// Unspecified must be taken AT FACE VALUE as UTC, not run through
    /// ToUniversalTime(): that method treats Unspecified as the machine's
    /// local time and shifts it by the server's offset — which is exactly
    /// the 10-hour class of bug C8 exists to remove, reintroduced one
    /// layer down.
    /// </summary>
    private static DateTime Normalise(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
