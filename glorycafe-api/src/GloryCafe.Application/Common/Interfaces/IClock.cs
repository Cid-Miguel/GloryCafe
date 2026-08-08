namespace GloryCafe.Application.Common.Interfaces;

/// <summary>
/// The single source of time. Nothing outside this interface may read
/// the clock: the business runs in <c>Australia/Brisbane</c> while
/// servers run in UTC, so anything that reaches for
/// <c>DateTime.Now</c> or <c>ToLocalTime()</c> is correct only by
/// accident of where it happens to be deployed.
/// </summary>
public interface IClock
{
    DateTime UtcNow { get; }

    DateOnly TodayInBusinessTimeZone { get; }

    /// <summary>
    /// Converts an instant to the cafe's wall-clock time. Use this for
    /// anything a customer or a barista reads — pickup times on a
    /// receipt, opening-hours checks — never <c>ToLocalTime()</c>, which
    /// resolves against the server's timezone. (GC-007 · C8)
    /// </summary>
    DateTime ToBusinessTime(DateTime utc);
}
