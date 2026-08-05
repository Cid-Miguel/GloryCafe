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
    public DateTime UtcNow { get; set; } = new(2026, 8, 5, 23, 0, 0, DateTimeKind.Utc);

    public DateOnly TodayInBusinessTimeZone { get; set; } = new(2026, 8, 6);
}
