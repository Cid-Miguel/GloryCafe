using GloryCafe.Infrastructure.Common;

namespace GloryCafe.Tests.Infrastructure.Common;

/// <summary>
/// The conversion C8 depends on. Brisbane is UTC+10 with no daylight
/// saving, which is what makes these expectations stable year-round.
/// </summary>
public class SystemClockTests
{
    private readonly SystemClock _clock = new();

    [Fact]
    public void ToBusinessTime_ConvertsUtcToBrisbane()
    {
        var utc = new DateTime(2026, 8, 5, 23, 0, 0, DateTimeKind.Utc);

        var brisbane = _clock.ToBusinessTime(utc);

        Assert.Equal(new DateTime(2026, 8, 6, 9, 0, 0), brisbane);
    }

    /// <summary>
    /// The regression Codex caught in review: ToUniversalTime() treats an
    /// Unspecified value as the machine's LOCAL time and shifts it by the
    /// server's offset. On a non-UTC host that silently reintroduced the
    /// hours-off bug C8 exists to remove. Unspecified must be taken at
    /// face value as UTC.
    /// </summary>
    [Fact]
    public void ToBusinessTime_TreatsUnspecifiedAsUtcRatherThanMachineLocal()
    {
        var unspecified = new DateTime(2026, 8, 5, 23, 0, 0, DateTimeKind.Unspecified);

        var brisbane = _clock.ToBusinessTime(unspecified);

        // Same answer as the Utc case above — independent of where this
        // test happens to run.
        Assert.Equal(new DateTime(2026, 8, 6, 9, 0, 0), brisbane);
    }

    [Fact]
    public void ToBusinessTime_ConvertsLocalThroughUtc()
    {
        var utc = new DateTime(2026, 8, 5, 23, 0, 0, DateTimeKind.Utc);

        var fromLocal = _clock.ToBusinessTime(utc.ToLocalTime());

        Assert.Equal(new DateTime(2026, 8, 6, 9, 0, 0), fromLocal);
    }

    [Fact]
    public void TodayInBusinessTimeZone_UsesTheBusinessDayNotTheUtcDay()
    {
        // Late-evening UTC is already the next day in Brisbane, which is
        // the whole reason the daily order number keys off this.
        var today = _clock.TodayInBusinessTimeZone;
        var expected = DateOnly.FromDateTime(_clock.ToBusinessTime(_clock.UtcNow));

        Assert.Equal(expected, today);
    }
}
